using Microsoft.Extensions.Logging;
using NotBook.Application.Exceptions;
using NotBook.Domain.Entities;
using NotBook.Domain.Sessions;
using NotBook.Domain.Timers;

namespace NotBook.Application.Sessions
{
    // Who is where, who is host, and the timer for each live session, all live only
    // here, in memory (D5's "no Participants table" decision). Business logic like
    // host handover and the timer belongs here, in Application, not tangled with
    // SignalR in the APIs layer.
    //
    // Concurrency pattern, kept for every method that mutates state: take the lock,
    // mutate state and build any DTOs a notification needs, release the lock, THEN
    // await the notifier/store. Never await while holding the lock.
    public class LiveSessionRegistry : ILiveSessionRegistry
    {
        private readonly object _lock = new();
        private readonly Dictionary<Guid, LiveSession> _sessions = new();
        private readonly Dictionary<Guid, Guid> _userSession = new(); // userId -> sessionId
        private readonly Dictionary<string, (Guid UserId, Guid SessionId)> _connections = new(); // connectionId -> owner

        // Sessions that have ended. Closes a race: the hub reads "session is active"
        // from the DB, then before it calls JoinAsync, the ticker ends that same
        // session (it just went empty). Without this, JoinAsync would lazily resurrect
        // a session that has already ended. Reset on restart, where the DB's
        // EndedAtUtc filter (SessionRepository.GetActiveByJoinCodeAsync) takes over.
        private readonly HashSet<Guid> _endedSessionIds = new();

        private readonly TimeProvider _clock;
        private readonly ISessionNotifier _notifier;
        private readonly ILiveSessionStore _store;
        private readonly ILogger<LiveSessionRegistry> _logger;

        public LiveSessionRegistry(
            TimeProvider clock, ISessionNotifier notifier, ILiveSessionStore store, ILogger<LiveSessionRegistry> logger)
        {
            _clock = clock;
            _notifier = notifier;
            _store = store;
            _logger = logger;
        }

        private DateTimeOffset Now => _clock.GetUtcNow();

        public async Task<SessionStateDto> JoinAsync(LiveSessionInfo info, ParticipantIdentity identity, string connectionId)
        {
            SessionStateDto state;

            lock (_lock)
            {
                if (_endedSessionIds.Contains(info.SessionId))
                    throw new NotFoundException("Session has ended");

                if (_userSession.TryGetValue(identity.UserId, out var existingSessionId) && existingSessionId != info.SessionId)
                    throw new BusinessRuleException("You are already in another session");

                if (!_sessions.TryGetValue(info.SessionId, out var session))
                {
                    var durations = new SessionDurations(info.WorkMinutes, info.BreakMinutes);
                    session = new LiveSession
                    {
                        SessionId = info.SessionId,
                        JoinCode = info.JoinCode,
                        Name = info.Name,
                        Durations = durations,
                        Timer = SessionTimer.Initial(durations),
                        HostUserId = identity.UserId // the first joiner becomes host, not the DB creator
                    };
                    _sessions[info.SessionId] = session;
                }

                var isNewParticipant = !session.Participants.ContainsKey(identity.UserId);
                if (isNewParticipant && session.Participants.Count >= SessionRules.MaxParticipants)
                    throw new BusinessRuleException("Session is full");

                if (!session.Participants.TryGetValue(identity.UserId, out var participant))
                {
                    participant = new LiveParticipant
                    {
                        UserId = identity.UserId,
                        DisplayName = identity.DisplayName,
                        JoinedAtUtc = Now
                    };
                    session.Participants[identity.UserId] = participant;
                }
                else
                {
                    // Rejoin (within grace, or the same connection invoking twice):
                    // JoinedAtUtc is deliberately left untouched.
                    participant.DisplayName = identity.DisplayName;
                }

                participant.GraceExpiresAtUtc = null; // cancels any pending removal
                participant.ConnectionIds.Add(connectionId);

                _userSession[identity.UserId] = info.SessionId;
                _connections[connectionId] = (identity.UserId, info.SessionId);

                session.Version++;
                state = BuildStateDto(session);
            }

            await NotifyStateAsync(state);
            return state;
        }

        public Task DisconnectAsync(string connectionId)
        {
            SessionStateDto? state = null;

            lock (_lock)
            {
                if (!_connections.Remove(connectionId, out var owner))
                    return Task.CompletedTask; // this connection never joined a session

                if (!_sessions.TryGetValue(owner.SessionId, out var session) ||
                    !session.Participants.TryGetValue(owner.UserId, out var participant))
                    return Task.CompletedTask;

                participant.ConnectionIds.Remove(connectionId);

                // Another live connection (a second tab, or they already reconnected
                // before we noticed this one died) — they never left.
                if (participant.ConnectionIds.Count > 0)
                    return Task.CompletedTask;

                participant.GraceExpiresAtUtc = Now + SessionRules.GracePeriod;
                session.Version++;
                state = BuildStateDto(session);

                _logger.LogInformation(
                    "[GRACE STARTED] User {UserId} in session {SessionId}", owner.UserId, owner.SessionId);
            }

            // isConnected just flipped for this participant — worth an immediate
            // broadcast even though grace hasn't expired.
            return NotifyStateAsync(state!);
        }

        public async Task LeaveAsync(Guid userId)
        {
            SessionStateDto? state = null;
            List<string>? removedConnectionIds = null;
            Guid sessionId = default;
            var ended = false;

            lock (_lock)
            {
                if (!_userSession.TryGetValue(userId, out sessionId))
                    return; // nothing to do — keeps the hub method idempotent

                var session = _sessions[sessionId];
                var participant = session.Participants[userId];

                removedConnectionIds = participant.ConnectionIds.ToList();
                foreach (var connId in removedConnectionIds)
                    _connections.Remove(connId);

                session.Participants.Remove(userId);
                _userSession.Remove(userId);

                if (session.Participants.Count == 0)
                {
                    _sessions.Remove(sessionId);
                    _endedSessionIds.Add(sessionId);
                    ended = true;
                }
                else
                {
                    if (session.HostUserId == userId)
                        session.HostUserId = PickNewHost(session);

                    session.Version++;
                    state = BuildStateDto(session);
                }
            }

            await NotifyRemovedAsync(sessionId, removedConnectionIds!, RemovalReason.Left);

            if (ended)
                await MarkEndedSafeAsync(sessionId, Now.UtcDateTime);
            else
                await NotifyStateAsync(state!);
        }

        public async Task TickAsync(CancellationToken ct)
        {
            List<SessionStateDto> changedStates = new();
            List<Guid> endedSessionIds = new();
            List<FocusRecord> newFocusRecords = new();
            var now = Now;

            lock (_lock)
            {
                List<Guid>? emptySessionIds = null;

                foreach (var session in _sessions.Values)
                {
                    var changed = false;

                    // --- Grace expiry ---
                    List<Guid>? expiredUserIds = null;
                    foreach (var participant in session.Participants.Values)
                    {
                        if (participant.GraceExpiresAtUtc is { } expiresAt && expiresAt <= now)
                            (expiredUserIds ??= new()).Add(participant.UserId);
                    }

                    if (expiredUserIds != null)
                    {
                        var hostRemoved = false;

                        foreach (var userId in expiredUserIds)
                        {
                            session.Participants.Remove(userId);
                            _userSession.Remove(userId);
                            if (session.HostUserId == userId)
                                hostRemoved = true;

                            _logger.LogInformation(
                                "[GRACE EXPIRED] User {UserId} removed from session {SessionId}", userId, session.SessionId);
                        }

                        if (session.Participants.Count == 0)
                        {
                            (emptySessionIds ??= new()).Add(session.SessionId);
                            continue; // no point advancing the timer of a session about to end
                        }

                        if (hostRemoved)
                            session.HostUserId = PickNewHost(session);

                        changed = true;
                    }

                    // --- Timer advance ---
                    var (nextTimer, completed) = session.Timer.Advance(now, session.Durations);
                    if (completed.Count > 0)
                    {
                        session.Timer = nextTimer;
                        changed = true;

                        // D6: a completed Work phase earns a FocusRecord for every
                        // participant who is currently connected — someone mid-grace
                        // has ConnectionIds empty (IsConnected false) and doesn't count.
                        // A skipped or reset phase never reaches here (Advance only
                        // reports phases that finished by running out the clock).
                        foreach (var phase in completed)
                        {
                            if (phase.Phase != TimerPhase.Work)
                                continue;

                            foreach (var participant in session.Participants.Values)
                            {
                                if (!participant.IsConnected)
                                    continue;

                                newFocusRecords.Add(new FocusRecord
                                {
                                    UserId = participant.UserId,
                                    SessionId = session.SessionId,
                                    WorkMinutes = (int)phase.Duration.TotalMinutes,
                                    CompletedAtUtc = phase.EndedAtUtc.UtcDateTime
                                });
                            }
                        }
                    }

                    if (changed)
                    {
                        session.Version++;
                        changedStates.Add(BuildStateDto(session));
                    }
                }

                if (emptySessionIds != null)
                {
                    foreach (var id in emptySessionIds)
                    {
                        _sessions.Remove(id);
                        _endedSessionIds.Add(id);
                        endedSessionIds.Add(id);
                    }
                }
            }

            foreach (var state in changedStates)
                await NotifyStateAsync(state);

            foreach (var sessionId in endedSessionIds)
                await MarkEndedSafeAsync(sessionId, now.UtcDateTime);

            await AddFocusRecordsSafeAsync(newFocusRecords);
        }

        public async Task<SessionStateDto> StartAsync(Guid userId)
        {
            SessionStateDto state;
            lock (_lock)
            {
                var session = GetSessionAsHost(userId);
                session.Timer = session.Timer.Start(Now);
                session.Version++;
                state = BuildStateDto(session);
            }
            await NotifyStateAsync(state);
            return state;
        }

        public async Task<SessionStateDto> PauseAsync(Guid userId)
        {
            SessionStateDto state;
            lock (_lock)
            {
                var session = GetSessionAsHost(userId);
                session.Timer = session.Timer.Pause(Now);
                session.Version++;
                state = BuildStateDto(session);
            }
            await NotifyStateAsync(state);
            return state;
        }

        public async Task<SessionStateDto> SkipAsync(Guid userId)
        {
            SessionStateDto state;
            lock (_lock)
            {
                var session = GetSessionAsHost(userId);
                session.Timer = session.Timer.Skip(Now, session.Durations);
                session.Version++;
                state = BuildStateDto(session);
            }
            await NotifyStateAsync(state);
            return state;
        }

        public async Task<SessionStateDto> ResetAsync(Guid userId)
        {
            SessionStateDto state;
            lock (_lock)
            {
                var session = GetSessionAsHost(userId);
                session.Timer = session.Timer.Reset(session.Durations);
                session.Version++;
                state = BuildStateDto(session);
            }
            await NotifyStateAsync(state);
            return state;
        }

        public async Task<SessionStateDto> UpdateDurationsAsync(Guid userId, int workMinutes, int breakMinutes)
        {
            if (!SessionDurations.TryCreate(workMinutes, breakMinutes, out var durations, out var error))
                throw new BusinessRuleException(error!);

            SessionStateDto state;
            Guid sessionId;

            lock (_lock)
            {
                var session = GetSessionAsHost(userId);
                sessionId = session.SessionId;
                session.Durations = durations!;
                session.Timer = session.Timer.ApplyDurations(durations!);
                session.Version++;
                state = BuildStateDto(session);
            }

            await NotifyStateAsync(state);
            await SaveDurationsSafeAsync(sessionId, workMinutes, breakMinutes, userId);
            return state;
        }

        public async Task KickAsync(Guid hostUserId, Guid targetUserId)
        {
            if (hostUserId == targetUserId)
                throw new BusinessRuleException("You cannot kick yourself");

            SessionStateDto state;
            List<string> removedConnectionIds;
            Guid sessionId;

            lock (_lock)
            {
                var session = GetSessionAsHost(hostUserId);
                sessionId = session.SessionId;

                if (!session.Participants.TryGetValue(targetUserId, out var target))
                    throw new NotFoundException("That participant is not in this session");

                removedConnectionIds = target.ConnectionIds.ToList();
                foreach (var connId in removedConnectionIds)
                    _connections.Remove(connId);

                session.Participants.Remove(targetUserId);
                _userSession.Remove(targetUserId);

                session.Version++;
                state = BuildStateDto(session);
            }

            await NotifyRemovedAsync(sessionId, removedConnectionIds, RemovalReason.Kicked);
            await NotifyStateAsync(state);
        }

        public int GetParticipantCount(Guid sessionId)
        {
            lock (_lock)
            {
                return _sessions.TryGetValue(sessionId, out var session) ? session.Participants.Count : 0;
            }
        }

        public (Guid SessionId, string JoinCode)? GetCurrentSession(Guid userId)
        {
            lock (_lock)
            {
                if (!_userSession.TryGetValue(userId, out var sessionId))
                    return null;

                return (sessionId, _sessions[sessionId].JoinCode);
            }
        }

        public int CountUsersInSessions()
        {
            lock (_lock)
            {
                return _userSession.Count;
            }
        }

        public bool IsUserLive(Guid userId)
        {
            lock (_lock)
            {
                return _userSession.ContainsKey(userId);
            }
        }

        // Must be called while holding _lock. Throws BusinessRuleException if the
        // caller isn't in a session, ForbiddenException if they're in one but aren't host.
        private LiveSession GetSessionAsHost(Guid userId)
        {
            if (!_userSession.TryGetValue(userId, out var sessionId))
                throw new BusinessRuleException("You are not in a session");

            var session = _sessions[sessionId];
            if (session.HostUserId != userId)
                throw new ForbiddenException("Only the host can do that");

            return session;
        }

        // Oldest remaining participant by join time, preferring one who is currently
        // connected over one who is themselves mid-grace.
        private static Guid PickNewHost(LiveSession session)
        {
            var connected = session.Participants.Values
                .Where(p => p.IsConnected)
                .OrderBy(p => p.JoinedAtUtc)
                .FirstOrDefault();

            return (connected ?? session.Participants.Values.OrderBy(p => p.JoinedAtUtc).First()).UserId;
        }

        private SessionStateDto BuildStateDto(LiveSession session)
        {
            var participants = session.Participants.Values
                .OrderBy(p => p.JoinedAtUtc)
                .Select(p => new ParticipantDto(p.UserId, p.DisplayName, p.IsConnected, p.UserId == session.HostUserId))
                .ToList();

            var timer = session.Timer;
            var timerDto = new TimerSnapshotDto(
                timer.Phase,
                timer.IsRunning,
                timer.PhaseEndsAtUtc,
                (long)timer.RemainingWhenPaused.TotalMilliseconds,
                (long)timer.PhaseDuration.TotalMilliseconds,
                Now);

            return new SessionStateDto(
                session.SessionId, session.JoinCode, session.Name,
                session.Durations.WorkMinutes, session.Durations.BreakMinutes,
                session.HostUserId, session.Version, participants, timerDto);
        }

        private async Task NotifyStateAsync(SessionStateDto state)
        {
            try
            {
                await _notifier.SessionStateChangedAsync(state);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error broadcasting state for session {SessionId}", state.SessionId);
            }
        }

        private async Task NotifyRemovedAsync(Guid sessionId, IReadOnlyCollection<string> connectionIds, RemovalReason reason)
        {
            try
            {
                await _notifier.ParticipantRemovedAsync(sessionId, connectionIds, reason);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error notifying removal for session {SessionId}", sessionId);
            }
        }

        private async Task MarkEndedSafeAsync(Guid sessionId, DateTime endedAtUtc)
        {
            try
            {
                await _store.MarkEndedAsync(sessionId, endedAtUtc);
                _logger.LogInformation("[SESSION ENDED] {SessionId}", sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking session {SessionId} ended", sessionId);
            }
        }

        private async Task SaveDurationsSafeAsync(Guid sessionId, int workMinutes, int breakMinutes, Guid updatedByUserId)
        {
            try
            {
                await _store.SaveDurationsAsync(sessionId, workMinutes, breakMinutes, updatedByUserId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving durations for session {SessionId}", sessionId);
            }
        }

        private async Task AddFocusRecordsSafeAsync(IReadOnlyList<FocusRecord> records)
        {
            if (records.Count == 0)
                return;

            try
            {
                await _store.AddFocusRecordsAsync(records);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving {Count} focus records", records.Count);
            }
        }
    }
}

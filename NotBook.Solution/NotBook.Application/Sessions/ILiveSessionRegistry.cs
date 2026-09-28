namespace NotBook.Application.Sessions
{
    public interface ILiveSessionRegistry
    {
        // Lazily creates the LiveSession from `info` on the first successful join
        // (D5: after a restart, the timer/participant state rebuilds from whoever
        // rejoins, rather than from anything persisted). Throws NotFoundException if
        // the session was already ended in memory (closes a race with the ticker),
        // BusinessRuleException if the user is active in a different session or the
        // session is already at the participant cap.
        Task<SessionStateDto> JoinAsync(LiveSessionInfo info, ParticipantIdentity identity, string connectionId);

        Task DisconnectAsync(string connectionId);

        // Explicit leave: immediate, no grace. Hands over host immediately if needed,
        // ends the session immediately if it's now empty. A no-op if the user isn't
        // currently in a session (keeps the hub method idempotent).
        Task LeaveAsync(Guid userId);

        // Called once a second by SessionTickerService: expires due grace periods,
        // hands over host/ends sessions as a result, and flips due timer phases.
        Task TickAsync(CancellationToken ct);

        // Host-only commands. Throw BusinessRuleException if the caller isn't in a
        // session, ForbiddenException if they're in one but aren't its host.
        Task<SessionStateDto> StartAsync(Guid userId);
        Task<SessionStateDto> PauseAsync(Guid userId);
        Task<SessionStateDto> SkipAsync(Guid userId);
        Task<SessionStateDto> ResetAsync(Guid userId);

        // Validates durations itself (BusinessRuleException on failure); applies from
        // the next phase unless the timer is pristine, in which case immediately.
        Task<SessionStateDto> UpdateDurationsAsync(Guid userId, int workMinutes, int breakMinutes);

        // Instant removal, no grace; the target may rejoin with the code afterward.
        Task KickAsync(Guid hostUserId, Guid targetUserId);

        int GetParticipantCount(Guid sessionId);
        (Guid SessionId, string JoinCode)? GetCurrentSession(Guid userId);
        int CountUsersInSessions();
        bool IsUserLive(Guid userId);
    }
}

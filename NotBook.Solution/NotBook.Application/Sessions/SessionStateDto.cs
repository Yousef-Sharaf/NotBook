using NotBook.Domain.Timers;

namespace NotBook.Application.Sessions
{
    public enum RemovalReason { Kicked, Left }

    public record ParticipantDto(Guid UserId, string DisplayName, bool IsConnected, bool IsHost);

    // The D2 snapshot shape: clients count down locally from PhaseEndsAtUtc (while
    // running) using ServerNowUtc to correct for clock drift, or just show
    // RemainingWhenPausedMs directly (while paused).
    public record TimerSnapshotDto(
        TimerPhase Phase,
        bool IsRunning,
        DateTimeOffset? PhaseEndsAtUtc,
        long RemainingWhenPausedMs,
        long PhaseDurationMs,
        DateTimeOffset ServerNowUtc);

    public record SessionStateDto(
        Guid SessionId,
        string JoinCode,
        string? Name,
        int WorkMinutes,
        int BreakMinutes,
        Guid HostUserId,
        long Version,
        IReadOnlyList<ParticipantDto> Participants,
        TimerSnapshotDto Timer);

    public record SessionRemovalDto(Guid SessionId, RemovalReason Reason);

    // What the registry needs to lazily create a LiveSession on the first join (D5:
    // after a restart, a session is rebuilt from whichever data the hub already has).
    public record LiveSessionInfo(Guid SessionId, string JoinCode, string? Name, int WorkMinutes, int BreakMinutes);

    // What the registry needs about the joining user, without depending on the User entity.
    public record ParticipantIdentity(Guid UserId, string DisplayName);
}

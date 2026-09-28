namespace NotBook.Application.Sessions
{
    // A participant is "present" while ConnectionIds is non-empty. GraceExpiresAtUtc is
    // set the moment their last connection drops and cleared the moment they rejoin —
    // grace is data the ticker checks, not a Task.Delay/CancellationTokenSource pair.
    internal sealed class LiveParticipant
    {
        public required Guid UserId { get; init; }
        public required string DisplayName { get; set; }
        public DateTimeOffset JoinedAtUtc { get; set; }
        public HashSet<string> ConnectionIds { get; } = new();
        public DateTimeOffset? GraceExpiresAtUtc { get; set; }

        public bool IsConnected => ConnectionIds.Count > 0;
    }
}

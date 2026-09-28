namespace NotBook.Application.Presence
{
    public record PresenceCountsDto(int Online, int InSession);

    public interface IPresenceTracker
    {
        void Connect(Guid visitorId, string connectionId);
        void Disconnect(string connectionId);

        // For sending the current snapshot to one newly-connected caller, bypassing
        // the broadcast throttle in TryTakeBroadcast.
        PresenceCountsDto GetCurrentCounts(int inSessionCount);

        // True only if the counts actually changed AND at least 5s passed since the
        // last broadcast — called once a second from the ticker, so this is what
        // keeps "CountsUpdated" from firing every single tick.
        bool TryTakeBroadcast(DateTimeOffset now, int inSessionCount, out PresenceCountsDto counts);
    }
}

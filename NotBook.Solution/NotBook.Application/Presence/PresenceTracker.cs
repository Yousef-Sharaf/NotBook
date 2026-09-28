namespace NotBook.Application.Presence
{
    // "Online" counts unique browsers, not tabs: a browser keeps one visitorId in
    // localStorage, and several tabs from the same browser all connect with it, so
    // they collapse to one entry here.
    public class PresenceTracker : IPresenceTracker
    {
        private static readonly TimeSpan BroadcastThrottle = TimeSpan.FromSeconds(5);

        private readonly object _lock = new();
        private readonly Dictionary<Guid, HashSet<string>> _visitors = new(); // visitorId -> connectionIds
        private readonly Dictionary<string, Guid> _connectionVisitor = new(); // connectionId -> visitorId

        private PresenceCountsDto? _lastBroadcast;
        private DateTimeOffset _lastBroadcastAtUtc = DateTimeOffset.MinValue;

        public void Connect(Guid visitorId, string connectionId)
        {
            lock (_lock)
            {
                if (!_visitors.TryGetValue(visitorId, out var connections))
                    _visitors[visitorId] = connections = new();

                connections.Add(connectionId);
                _connectionVisitor[connectionId] = visitorId;
            }
        }

        public void Disconnect(string connectionId)
        {
            lock (_lock)
            {
                if (!_connectionVisitor.Remove(connectionId, out var visitorId))
                    return;

                if (_visitors.TryGetValue(visitorId, out var connections))
                {
                    connections.Remove(connectionId);
                    if (connections.Count == 0)
                        _visitors.Remove(visitorId);
                }
            }
        }

        public PresenceCountsDto GetCurrentCounts(int inSessionCount)
        {
            lock (_lock)
            {
                return new PresenceCountsDto(_visitors.Count, inSessionCount);
            }
        }

        public bool TryTakeBroadcast(DateTimeOffset now, int inSessionCount, out PresenceCountsDto counts)
        {
            lock (_lock)
            {
                counts = new PresenceCountsDto(_visitors.Count, inSessionCount);

                if (_lastBroadcast is { } last && last == counts)
                    return false;

                if (now - _lastBroadcastAtUtc < BroadcastThrottle)
                    return false;

                _lastBroadcast = counts;
                _lastBroadcastAtUtc = now;
                return true;
            }
        }
    }
}

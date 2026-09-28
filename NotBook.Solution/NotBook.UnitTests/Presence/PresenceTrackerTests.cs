using NotBook.Application.Presence;

namespace NotBook.UnitTests.Presence
{
    public class PresenceTrackerTests
    {
        [Fact]
        public void MultipleConnectionsSameVisitor_CountOnce()
        {
            var tracker = new PresenceTracker();
            var visitorId = Guid.NewGuid();

            tracker.Connect(visitorId, "conn-1");
            tracker.Connect(visitorId, "conn-2");

            Assert.Equal(1, tracker.GetCurrentCounts(0).Online);
        }

        [Fact]
        public void DisconnectingOneOfTwoConnections_StillCounted()
        {
            var tracker = new PresenceTracker();
            var visitorId = Guid.NewGuid();

            tracker.Connect(visitorId, "conn-1");
            tracker.Connect(visitorId, "conn-2");
            tracker.Disconnect("conn-1");

            Assert.Equal(1, tracker.GetCurrentCounts(0).Online);
        }

        [Fact]
        public void DisconnectingLastConnection_RemovesVisitor()
        {
            var tracker = new PresenceTracker();
            var visitorId = Guid.NewGuid();

            tracker.Connect(visitorId, "conn-1");
            tracker.Disconnect("conn-1");

            Assert.Equal(0, tracker.GetCurrentCounts(0).Online);
        }

        [Fact]
        public void TryTakeBroadcast_FirstCallWithVisitors_ReturnsTrue()
        {
            var tracker = new PresenceTracker();
            tracker.Connect(Guid.NewGuid(), "conn-1");

            var ok = tracker.TryTakeBroadcast(DateTimeOffset.UtcNow, 0, out var counts);

            Assert.True(ok);
            Assert.Equal(1, counts.Online);
        }

        [Fact]
        public void TryTakeBroadcast_UnchangedCounts_ReturnsFalse()
        {
            var tracker = new PresenceTracker();
            tracker.Connect(Guid.NewGuid(), "conn-1");
            var now = DateTimeOffset.UtcNow;

            tracker.TryTakeBroadcast(now, 0, out _);
            var ok = tracker.TryTakeBroadcast(now.AddSeconds(10), 0, out _);

            Assert.False(ok);
        }

        [Fact]
        public void TryTakeBroadcast_ChangedButWithinThrottle_ReturnsFalseThenTrueAfterThrottle()
        {
            var tracker = new PresenceTracker();
            var now = DateTimeOffset.UtcNow;

            tracker.Connect(Guid.NewGuid(), "conn-1");
            tracker.TryTakeBroadcast(now, 0, out _); // establishes the baseline broadcast

            tracker.Connect(Guid.NewGuid(), "conn-2"); // count changed: 1 -> 2

            var tooSoon = tracker.TryTakeBroadcast(now.AddSeconds(2), 0, out _);
            Assert.False(tooSoon);

            var afterThrottle = tracker.TryTakeBroadcast(now.AddSeconds(6), 0, out var counts);
            Assert.True(afterThrottle);
            Assert.Equal(2, counts.Online);
        }
    }
}

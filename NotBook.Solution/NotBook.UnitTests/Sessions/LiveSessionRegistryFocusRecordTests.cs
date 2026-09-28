using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NotBook.Application.Sessions;
using NotBook.UnitTests.Fakes;

namespace NotBook.UnitTests.Sessions
{
    public class LiveSessionRegistryFocusRecordTests
    {
        private static (LiveSessionRegistry Registry, FakeTimeProvider Clock, FakeSessionNotifier Notifier, FakeLiveSessionStore Store) Create()
        {
            var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
            var notifier = new FakeSessionNotifier();
            var store = new FakeLiveSessionStore();
            var registry = new LiveSessionRegistry(clock, notifier, store, NullLogger<LiveSessionRegistry>.Instance);
            return (registry, clock, notifier, store);
        }

        private static LiveSessionInfo Info(Guid sessionId) => new(sessionId, "ABC123", "Test", 25, 5);
        private static ParticipantIdentity Identity(Guid userId, string name = "User") => new(userId, name);

        [Fact]
        public async Task WorkPhaseCompletes_OnlyConnectedParticipantsGetRecords()
        {
            var (registry, clock, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var connected = Guid.NewGuid();
            var disconnected = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(connected, "Connected"), "conn-1");
            await registry.JoinAsync(Info(sessionId), Identity(disconnected, "Disconnected"), "conn-2");
            await registry.StartAsync(connected);

            await registry.DisconnectAsync("conn-2"); // enters grace, still counted as "in" the session

            clock.Advance(TimeSpan.FromMinutes(25) + TimeSpan.FromSeconds(1));
            await registry.TickAsync(CancellationToken.None);

            Assert.Contains(store.FocusRecords, r => r.UserId == connected && r.SessionId == sessionId);
            Assert.DoesNotContain(store.FocusRecords, r => r.UserId == disconnected);
        }

        [Fact]
        public async Task WorkPhaseCompletes_RecordsOriginalWorkMinutes_EvenAfterADurationChangeMidPhase()
        {
            var (registry, clock, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            await registry.StartAsync(host); // Work phase locked in at 25 min, already running

            // Changing durations mid-phase must not retroactively change what this
            // already-running phase is worth (ApplyDurations only takes effect
            // immediately for a pristine, not-yet-started timer).
            await registry.UpdateDurationsAsync(host, 50, 10);

            clock.Advance(TimeSpan.FromMinutes(25) + TimeSpan.FromSeconds(1));
            await registry.TickAsync(CancellationToken.None);

            var record = Assert.Single(store.FocusRecords);
            Assert.Equal(25, record.WorkMinutes);
        }

        [Fact]
        public async Task Skip_NeverRecordsFocus()
        {
            var (registry, _, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            await registry.StartAsync(host);
            await registry.SkipAsync(host);

            Assert.Empty(store.FocusRecords);
        }

        [Fact]
        public async Task BreakPhaseCompleting_DoesNotRecordFocus()
        {
            var (registry, clock, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            await registry.StartAsync(host);

            // A full Work(25) + Break(5) cycle.
            clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1));
            await registry.TickAsync(CancellationToken.None);

            // Only the Work phase produced a record, not the Break phase after it.
            Assert.Single(store.FocusRecords);
        }
    }
}

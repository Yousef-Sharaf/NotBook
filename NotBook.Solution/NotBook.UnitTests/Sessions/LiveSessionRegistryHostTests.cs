using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NotBook.Application.Exceptions;
using NotBook.Application.Sessions;
using NotBook.Domain.Timers;
using NotBook.UnitTests.Fakes;

namespace NotBook.UnitTests.Sessions
{
    public class LiveSessionRegistryHostTests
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
        public async Task NonHost_StartTimer_ThrowsForbidden()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var guest = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            await registry.JoinAsync(Info(sessionId), Identity(guest, "Guest"), "conn-guest");

            await Assert.ThrowsAsync<ForbiddenException>(() => registry.StartAsync(guest));
        }

        [Fact]
        public async Task NotInAnySession_StartTimer_ThrowsBusinessRule()
        {
            var (registry, _, _, _) = Create();
            await Assert.ThrowsAsync<BusinessRuleException>(() => registry.StartAsync(Guid.NewGuid()));
        }

        [Fact]
        public async Task Host_StartThenPause_CapturesRemainingTime()
        {
            var (registry, clock, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");

            var started = await registry.StartAsync(host);
            Assert.True(started.Timer.IsRunning);

            clock.Advance(TimeSpan.FromMinutes(5));
            var paused = await registry.PauseAsync(host);

            Assert.False(paused.Timer.IsRunning);
            Assert.Equal(TimeSpan.FromMinutes(20).TotalMilliseconds, paused.Timer.RemainingWhenPausedMs);
        }

        [Fact]
        public async Task Host_Skip_MovesToBreak()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            var state = await registry.SkipAsync(host);

            Assert.Equal(TimerPhase.Break, state.Timer.Phase);
        }

        [Fact]
        public async Task Host_Reset_ReturnsToWorkPaused()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            await registry.StartAsync(host);
            await registry.SkipAsync(host);

            var reset = await registry.ResetAsync(host);

            Assert.Equal(TimerPhase.Work, reset.Timer.Phase);
            Assert.False(reset.Timer.IsRunning);
        }

        [Fact]
        public async Task UpdateDurations_Invalid_ThrowsBusinessRule_DoesNotPersist()
        {
            var (registry, _, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");

            await Assert.ThrowsAsync<BusinessRuleException>(() => registry.UpdateDurationsAsync(host, 25, 50)); // 50 > 20% of 25

            Assert.Empty(store.DurationSaves);
        }

        [Fact]
        public async Task UpdateDurations_Valid_PersistsWithUpdatedBy()
        {
            var (registry, _, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            var state = await registry.UpdateDurationsAsync(host, 50, 10);

            Assert.Equal(50, state.WorkMinutes);
            Assert.Equal(10, state.BreakMinutes);
            Assert.Contains(store.DurationSaves,
                s => s.SessionId == sessionId && s.WorkMinutes == 50 && s.BreakMinutes == 10 && s.UpdatedByUserId == host);
        }

        [Fact]
        public async Task Cap_21stNewParticipant_Rejected_RejoinStillAllowed()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();

            var userIds = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).ToList();
            for (var i = 0; i < 20; i++)
                await registry.JoinAsync(Info(sessionId), Identity(userIds[i], $"User{i}"), $"conn-{i}");

            var extraUser = Guid.NewGuid();
            await Assert.ThrowsAsync<BusinessRuleException>(
                () => registry.JoinAsync(Info(sessionId), Identity(extraUser, "Extra"), "conn-extra"));

            // An existing participant reconnecting (a second tab) is not blocked by the cap.
            var rejoinState = await registry.JoinAsync(Info(sessionId), Identity(userIds[0], "User0"), "conn-0-tab2");
            Assert.Equal(20, rejoinState.Participants.Count);
        }

        [Fact]
        public async Task Kick_NonHost_ThrowsForbidden()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var a = Guid.NewGuid();
            var b = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            await registry.JoinAsync(Info(sessionId), Identity(a, "A"), "conn-a");
            await registry.JoinAsync(Info(sessionId), Identity(b, "B"), "conn-b");

            await Assert.ThrowsAsync<ForbiddenException>(() => registry.KickAsync(a, b));
        }

        [Fact]
        public async Task Kick_Self_ThrowsBusinessRule()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");

            await Assert.ThrowsAsync<BusinessRuleException>(() => registry.KickAsync(host, host));
        }

        [Fact]
        public async Task Kick_RemovesParticipant_NotifiesRemoval_AndRejoinIsAllowed()
        {
            var (registry, _, notifier, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var guest = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            await registry.JoinAsync(Info(sessionId), Identity(guest, "Guest"), "conn-guest");

            await registry.KickAsync(host, guest);

            Assert.Equal(1, registry.GetParticipantCount(sessionId));
            Assert.Contains(notifier.Removals, r => r.SessionId == sessionId && r.Reason == RemovalReason.Kicked);

            var rejoinState = await registry.JoinAsync(Info(sessionId), Identity(guest, "Guest"), "conn-guest-2");
            Assert.Equal(2, rejoinState.Participants.Count);
        }

        [Fact]
        public async Task Kick_UnknownParticipant_ThrowsNotFound()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");

            await Assert.ThrowsAsync<NotFoundException>(() => registry.KickAsync(host, Guid.NewGuid()));
        }

        [Fact]
        public async Task TickAsync_TimerRunning_FlipsPhaseWhenDue()
        {
            var (registry, clock, notifier, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            await registry.StartAsync(host);

            clock.Advance(TimeSpan.FromMinutes(25) + TimeSpan.FromSeconds(1));
            await registry.TickAsync(CancellationToken.None);

            var latest = notifier.StateChanges.Last(s => s.SessionId == sessionId);
            Assert.Equal(TimerPhase.Break, latest.Timer.Phase);
        }

        [Fact]
        public async Task TickAsync_TimerNeverStarted_NoBroadcastEvenMuchLater()
        {
            var (registry, clock, notifier, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            var callsBefore = notifier.StateChanges.Count;

            clock.Advance(TimeSpan.FromHours(2));
            await registry.TickAsync(CancellationToken.None);

            Assert.Equal(callsBefore, notifier.StateChanges.Count); // paused timer: nothing to flip
        }
    }
}

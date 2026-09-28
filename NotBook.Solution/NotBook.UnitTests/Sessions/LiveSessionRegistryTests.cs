using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NotBook.Application.Exceptions;
using NotBook.Application.Sessions;
using NotBook.UnitTests.Fakes;

namespace NotBook.UnitTests.Sessions
{
    public class LiveSessionRegistryTests
    {
        private static (LiveSessionRegistry Registry, FakeTimeProvider Clock, FakeSessionNotifier Notifier, FakeLiveSessionStore Store) Create()
        {
            var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
            var notifier = new FakeSessionNotifier();
            var store = new FakeLiveSessionStore();
            var registry = new LiveSessionRegistry(clock, notifier, store, NullLogger<LiveSessionRegistry>.Instance);
            return (registry, clock, notifier, store);
        }

        private static LiveSessionInfo Info(Guid sessionId, string joinCode = "ABC123") =>
            new(sessionId, joinCode, "Test session", 25, 5);

        private static ParticipantIdentity Identity(Guid userId, string name = "User") => new(userId, name);

        [Fact]
        public async Task Join_FirstParticipant_BecomesHost()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            var state = await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");

            Assert.Equal(userId, state.HostUserId);
            Assert.Single(state.Participants);
            Assert.True(state.Participants[0].IsHost);
        }

        [Fact]
        public async Task Join_SecondParticipant_IsNotHost()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var guest = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-1");
            var state = await registry.JoinAsync(Info(sessionId), Identity(guest, "Guest"), "conn-2");

            Assert.Equal(host, state.HostUserId);
            Assert.Equal(2, state.Participants.Count);
        }

        [Fact]
        public async Task Join_SameUserTwoConnections_CountsAsOneParticipant()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");
            var state = await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-2");

            Assert.Single(state.Participants);
        }

        [Fact]
        public async Task Disconnect_OneOfTwoConnections_StaysConnected()
        {
            var (registry, clock, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");
            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-2");
            await registry.DisconnectAsync("conn-1");

            clock.Advance(TimeSpan.FromSeconds(20));
            await registry.TickAsync(CancellationToken.None);

            Assert.Equal(1, registry.GetParticipantCount(sessionId));
        }

        [Fact]
        public async Task Disconnect_LastConnection_RemovedOnlyAfterGraceExpires()
        {
            var (registry, clock, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");
            await registry.DisconnectAsync("conn-1");

            Assert.Equal(1, registry.GetParticipantCount(sessionId));

            clock.Advance(TimeSpan.FromSeconds(14));
            await registry.TickAsync(CancellationToken.None);
            Assert.Equal(1, registry.GetParticipantCount(sessionId));

            clock.Advance(TimeSpan.FromSeconds(2));
            await registry.TickAsync(CancellationToken.None);

            Assert.Equal(0, registry.GetParticipantCount(sessionId));
            Assert.Contains(store.EndedCalls, c => c.SessionId == sessionId);
        }

        [Fact]
        public async Task Rejoin_WithinGrace_CancelsRemoval()
        {
            var (registry, clock, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");
            await registry.DisconnectAsync("conn-1");

            clock.Advance(TimeSpan.FromSeconds(10));
            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-2");

            clock.Advance(TimeSpan.FromSeconds(10)); // 20s total from disconnect, past the 15s grace
            await registry.TickAsync(CancellationToken.None);

            Assert.Equal(1, registry.GetParticipantCount(sessionId));
        }

        [Fact]
        public async Task Join_AnotherSessionWhileActive_Throws()
        {
            var (registry, _, _, _) = Create();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(Guid.NewGuid()), Identity(userId), "conn-1");

            await Assert.ThrowsAsync<BusinessRuleException>(
                () => registry.JoinAsync(Info(Guid.NewGuid()), Identity(userId), "conn-2"));
        }

        [Fact]
        public async Task Join_DifferentSession_AllowedAfterGraceExpires()
        {
            var (registry, clock, _, _) = Create();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(Guid.NewGuid()), Identity(userId), "conn-1");
            await registry.DisconnectAsync("conn-1");

            clock.Advance(TimeSpan.FromSeconds(16));
            await registry.TickAsync(CancellationToken.None);

            var state = await registry.JoinAsync(Info(Guid.NewGuid()), Identity(userId), "conn-2");
            Assert.Single(state.Participants);
        }

        [Fact]
        public async Task HostGraceExpires_HandsOverToOldestRemainingParticipant()
        {
            var (registry, clock, notifier, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var second = Guid.NewGuid();
            var third = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            clock.Advance(TimeSpan.FromSeconds(1));
            await registry.JoinAsync(Info(sessionId), Identity(second, "Second"), "conn-second");
            clock.Advance(TimeSpan.FromSeconds(1));
            await registry.JoinAsync(Info(sessionId), Identity(third, "Third"), "conn-third");

            await registry.DisconnectAsync("conn-host");
            clock.Advance(TimeSpan.FromSeconds(16));
            await registry.TickAsync(CancellationToken.None);

            var latestState = notifier.StateChanges.Last(s => s.SessionId == sessionId);
            Assert.Equal(second, latestState.HostUserId);
        }

        [Fact]
        public async Task HostGraceExpires_PrefersConnectedOverDisconnectedOlderParticipant()
        {
            var (registry, clock, notifier, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var olderButDisconnected = Guid.NewGuid();
            var youngerButConnected = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            clock.Advance(TimeSpan.FromSeconds(1));
            await registry.JoinAsync(Info(sessionId), Identity(olderButDisconnected, "Older"), "conn-older");
            clock.Advance(TimeSpan.FromSeconds(1));
            await registry.JoinAsync(Info(sessionId), Identity(youngerButConnected, "Younger"), "conn-younger");

            // Host and "older" both drop; "older" never comes back before grace expires.
            await registry.DisconnectAsync("conn-host");
            await registry.DisconnectAsync("conn-older");

            clock.Advance(TimeSpan.FromSeconds(16));
            await registry.TickAsync(CancellationToken.None);

            var latestState = notifier.StateChanges.Last(s => s.SessionId == sessionId);
            Assert.Equal(youngerButConnected, latestState.HostUserId);
        }

        [Fact]
        public async Task Leave_NotHost_RemovesImmediately_NoGrace()
        {
            var (registry, _, notifier, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var guest = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            await registry.JoinAsync(Info(sessionId), Identity(guest, "Guest"), "conn-guest");

            await registry.LeaveAsync(guest);

            Assert.Equal(1, registry.GetParticipantCount(sessionId));
            Assert.Contains(notifier.Removals, r => r.SessionId == sessionId && r.Reason == RemovalReason.Left);
        }

        [Fact]
        public async Task Leave_Host_HandsOverImmediately()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var host = Guid.NewGuid();
            var guest = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(host, "Host"), "conn-host");
            await registry.JoinAsync(Info(sessionId), Identity(guest, "Guest"), "conn-guest");

            await registry.LeaveAsync(host);

            Assert.NotNull(registry.GetCurrentSession(guest));
        }

        [Fact]
        public async Task Leave_LastParticipant_EndsSessionImmediately()
        {
            var (registry, _, _, store) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");
            await registry.LeaveAsync(userId);

            Assert.Equal(0, registry.GetParticipantCount(sessionId));
            Assert.Contains(store.EndedCalls, c => c.SessionId == sessionId);
        }

        [Fact]
        public async Task Join_TombstonedSession_ThrowsNotFound()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(sessionId), Identity(userId), "conn-1");
            await registry.LeaveAsync(userId); // ends and tombstones the session

            await Assert.ThrowsAsync<NotFoundException>(
                () => registry.JoinAsync(Info(sessionId), Identity(Guid.NewGuid()), "conn-2"));
        }

        [Fact]
        public async Task Version_IncreasesOnEachChange()
        {
            var (registry, _, _, _) = Create();
            var sessionId = Guid.NewGuid();

            var state1 = await registry.JoinAsync(Info(sessionId), Identity(Guid.NewGuid()), "conn-1");
            var state2 = await registry.JoinAsync(Info(sessionId), Identity(Guid.NewGuid()), "conn-2");

            Assert.True(state2.Version > state1.Version);
        }

        [Fact]
        public void GetCurrentSession_UserNotInAnySession_ReturnsNull()
        {
            var (registry, _, _, _) = Create();
            Assert.Null(registry.GetCurrentSession(Guid.NewGuid()));
        }

        [Fact]
        public async Task CountUsersInSessions_CountsAcrossSessions()
        {
            var (registry, _, _, _) = Create();

            await registry.JoinAsync(Info(Guid.NewGuid()), Identity(Guid.NewGuid()), "conn-1");
            await registry.JoinAsync(Info(Guid.NewGuid()), Identity(Guid.NewGuid()), "conn-2");

            Assert.Equal(2, registry.CountUsersInSessions());
        }

        [Fact]
        public async Task IsUserLive_TrueWhileInSession_FalseAfterLeaving()
        {
            var (registry, _, _, _) = Create();
            var userId = Guid.NewGuid();

            await registry.JoinAsync(Info(Guid.NewGuid()), Identity(userId), "conn-1");
            Assert.True(registry.IsUserLive(userId));

            await registry.LeaveAsync(userId);
            Assert.False(registry.IsUserLive(userId));
        }
    }
}

using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using NotBook.Application.DTOs;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Sessions;
using NotBook.Domain.Timers;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Sessions
{
    public class SessionHubHostCommandTests : IClassFixture<NotBookApiFactory>, IAsyncLifetime
    {
        private readonly NotBookApiFactory _factory;
        private readonly List<HubConnection> _connections = new();

        public SessionHubHostCommandTests(NotBookApiFactory factory) => _factory = factory;

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            foreach (var connection in _connections)
                await connection.DisposeAsync();
        }

        private async Task<HubConnection> ConnectAsync(string token)
        {
            var connection = await _factory.ConnectSessionHubAsync(token);
            _connections.Add(connection);
            return connection;
        }

        private async Task<(SessionResultDto Session, HubConnection HostConn, HubConnection GuestConn,
            HubEventRecorder GuestEvents, AuthResultDto Host, AuthResultDto Guest)> SetUpSessionWithHostAndGuestAsync()
        {
            var httpClient = _factory.CreateClient();
            var host = await httpClient.DevLoginAsync("Host-" + Guid.NewGuid().ToString("N")[..8]);
            var guest = await httpClient.GuestLoginAsync("Guest-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await httpClient.CreateSessionAsync(host.Token);
            createResponse.EnsureSuccessStatusCode();
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            var hostConn = await ConnectAsync(host.Token);
            await hostConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            var guestConn = await ConnectAsync(guest.Token);
            var guestEvents = new HubEventRecorder(guestConn);
            await guestConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            return (session, hostConn, guestConn, guestEvents, host, guest);
        }

        [Fact]
        public async Task Host_StartTimer_GuestSeesRunningState()
        {
            var (_, hostConn, _, guestEvents, _, _) = await SetUpSessionWithHostAndGuestAsync();

            await hostConn.InvokeAsync<SessionStateDto>("StartTimer");

            var state = await guestEvents.WaitForStateAsync(s => s.Timer.IsRunning);
            Assert.True(state.Timer.IsRunning);
            Assert.Equal(TimerPhase.Work, state.Timer.Phase);
        }

        [Fact]
        public async Task NonHost_StartTimer_ThrowsHubException()
        {
            var (_, _, guestConn, _, _, _) = await SetUpSessionWithHostAndGuestAsync();

            var ex = await Assert.ThrowsAsync<HubException>(() => guestConn.InvokeAsync<SessionStateDto>("StartTimer"));
            Assert.Contains("host", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Host_UpdateDurations_BothSeeNewValues()
        {
            var (_, hostConn, _, guestEvents, _, _) = await SetUpSessionWithHostAndGuestAsync();

            await hostConn.InvokeAsync<SessionStateDto>("UpdateDurations", 50, 10);

            var state = await guestEvents.WaitForStateAsync(s => s.WorkMinutes == 50);
            Assert.Equal(50, state.WorkMinutes);
            Assert.Equal(10, state.BreakMinutes);
        }

        [Fact]
        public async Task Host_KicksGuest_GuestNotifiedThenCanRejoin()
        {
            var (session, hostConn, guestConn, guestEvents, _, guest) = await SetUpSessionWithHostAndGuestAsync();

            await hostConn.InvokeAsync("KickParticipant", guest.User.Id);

            var removal = await guestEvents.WaitForRemovalAsync(r => r.Reason == RemovalReason.Kicked);
            Assert.Equal(RemovalReason.Kicked, removal.Reason);

            // Rejoining with the same code still works.
            var rejoinState = await guestConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);
            Assert.Equal(2, rejoinState.Participants.Count);
        }

        [Fact]
        public async Task TimerRunsFullWorkPhase_FlipsToBreak_BothSeeIt()
        {
            var (_, hostConn, _, guestEvents, _, _) = await SetUpSessionWithHostAndGuestAsync();

            await hostConn.InvokeAsync<SessionStateDto>("StartTimer");
            _factory.Clock.Advance(TimeSpan.FromMinutes(25) + TimeSpan.FromSeconds(1));

            var state = await guestEvents.WaitForStateAsync(s => s.Timer.Phase == TimerPhase.Break, TimeSpan.FromSeconds(10));
            Assert.Equal(TimerPhase.Break, state.Timer.Phase);
            Assert.True(state.Timer.IsRunning);
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NotBook.Application.DTOs;
using NotBook.Application.Sessions;
using NotBook.Infrastructure.Data;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Sessions
{
    public class SessionHubTests : IClassFixture<NotBookApiFactory>, IAsyncLifetime
    {
        private readonly NotBookApiFactory _factory;
        private readonly List<HubConnection> _connections = new();

        public SessionHubTests(NotBookApiFactory factory) => _factory = factory;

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

        // Repeats "advance the clock, then wait briefly for the expected state" a few
        // times, so a single advance landing before an async server-side event (like a
        // disconnect) has been registered doesn't fail the test outright.
        private static async Task<SessionStateDto> RetryUntilAsync(
            Action advance, Func<Task<SessionStateDto>> waitFor, int attempts)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                advance();
                try
                {
                    return await waitFor();
                }
                catch (TimeoutException) when (attempt < attempts - 1)
                {
                    await Task.Delay(100);
                }
            }

            throw new TimeoutException("Timed out waiting for the expected state after retries.");
        }

        [Fact]
        public async Task Negotiate_WithoutToken_Returns401()
        {
            var client = _factory.CreateClient();

            var response = await client.PostAsync("/hubs/session/negotiate?negotiateVersion=1", content: null);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task JoinSession_TwoParticipants_BothSeeCorrectState()
        {
            var httpClient = _factory.CreateClient();
            var host = await httpClient.DevLoginAsync("Host-" + Guid.NewGuid().ToString("N")[..8]);
            var guest = await httpClient.GuestLoginAsync("Guest-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await httpClient.CreateSessionAsync(host.Token);
            createResponse.EnsureSuccessStatusCode();
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            var hostConn = await ConnectAsync(host.Token);
            var hostEvents = new HubEventRecorder(hostConn);
            var hostState = await hostConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            Assert.Equal(host.User.Id, hostState.HostUserId);
            Assert.Single(hostState.Participants);

            var guestConn = await ConnectAsync(guest.Token);
            var guestState = await guestConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            Assert.Equal(host.User.Id, guestState.HostUserId);
            Assert.Equal(2, guestState.Participants.Count);

            // The host's own connection should also have received the updated state.
            var hostSeenState = await hostEvents.WaitForStateAsync(s => s.Participants.Count == 2);
            Assert.Equal(2, hostSeenState.Participants.Count);
        }

        [Fact]
        public async Task HostDisconnects_GraceExpires_GuestBecomesHost()
        {
            var httpClient = _factory.CreateClient();
            var host = await httpClient.DevLoginAsync("Host-" + Guid.NewGuid().ToString("N")[..8]);
            var guest = await httpClient.GuestLoginAsync("Guest-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await httpClient.CreateSessionAsync(host.Token);
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            var hostConn = await ConnectAsync(host.Token);
            await hostConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            var guestConn = await ConnectAsync(guest.Token);
            var guestEvents = new HubEventRecorder(guestConn);
            await guestConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            await hostConn.StopAsync();

            // StopAsync() completing on the client is not a guarantee the server's
            // OnDisconnectedAsync (which registers the grace period) has run yet — a
            // pure client/server timing gap, not something the fake clock can close.
            // Retry the advance a few times so the first one landing before the
            // disconnect is registered doesn't fail the whole test.
            var afterHandover = await RetryUntilAsync(
                advance: () => _factory.Clock.Advance(TimeSpan.FromSeconds(16)),
                waitFor: () => guestEvents.WaitForStateAsync(s => s.HostUserId == guest.User.Id, TimeSpan.FromSeconds(2)),
                attempts: 5);

            Assert.Equal(guest.User.Id, afterHandover.HostUserId);
            Assert.Single(afterHandover.Participants); // the host's own participant expired too
        }

        [Fact]
        public async Task Leave_LastParticipant_EndsSession_JoinCodeThen404s()
        {
            var httpClient = _factory.CreateClient();
            var user = await httpClient.DevLoginAsync("Solo-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await httpClient.CreateSessionAsync(user.Token);
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            var connection = await ConnectAsync(user.Token);
            await connection.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);
            await connection.InvokeAsync("LeaveSession");

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbSession = await db.Sessions.AsNoTracking().FirstAsync(s => s.Id == session.Id);
            Assert.NotNull(dbSession.EndedAtUtc);

            var joinResponse = await httpClient.PostAsJsonAsync("/api/sessions/join", new { joinCode = session.JoinCode });
            Assert.Equal(HttpStatusCode.NotFound, joinResponse.StatusCode);
        }
    }
}

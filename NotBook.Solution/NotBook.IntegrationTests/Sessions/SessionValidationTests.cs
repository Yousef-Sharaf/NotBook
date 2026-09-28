using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using NotBook.Application.DTOs;
using NotBook.Application.Sessions;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Sessions
{
    public class SessionValidationTests : IClassFixture<NotBookApiFactory>
    {
        private readonly NotBookApiFactory _factory;

        public SessionValidationTests(NotBookApiFactory factory) => _factory = factory;

        [Fact]
        public async Task JoinSession_UnknownCode_Returns404()
        {
            var client = _factory.CreateClient();

            var response = await client.PostAsJsonAsync("/api/sessions/join", new { joinCode = "NOPE99" });

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        [Fact]
        public async Task CurrentSession_NotInOne_Returns204()
        {
            var client = _factory.CreateClient();
            var user = await client.DevLoginAsync("NoSession-" + Guid.NewGuid().ToString("N")[..8]);

            var request = new HttpRequestMessage(HttpMethod.Get, "/api/sessions/current");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user.Token);
            var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        [Fact]
        public async Task CurrentSession_InOne_Returns200WithJoinCode()
        {
            var client = _factory.CreateClient();
            var user = await client.DevLoginAsync("InSession-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await client.CreateSessionAsync(user.Token);
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            await using var connection = await _factory.ConnectSessionHubAsync(user.Token);
            await connection.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            var request = new HttpRequestMessage(HttpMethod.Get, "/api/sessions/current");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", user.Token);
            var response = await client.SendAsync(request);

            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal(session.JoinCode, body.GetProperty("joinCode").GetString());
        }

        [Fact]
        public async Task SessionHub_LongPolling_WithAuthorizationHeader_CanJoin()
        {
            var client = _factory.CreateClient();
            var user = await client.DevLoginAsync("LongPoll-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await client.CreateSessionAsync(user.Token);
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            // LongPolling is a plain HTTP-based transport: the header path, as opposed
            // to the WebSocket query-string path exercised elsewhere.
            await using var connection = await _factory.ConnectSessionHubAsync(user.Token, HttpTransportType.LongPolling);
            var state = await connection.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            Assert.Equal(user.User.Id, state.HostUserId);
        }
    }
}

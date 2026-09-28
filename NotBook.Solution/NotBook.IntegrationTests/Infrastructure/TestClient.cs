using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection; // AddJsonProtocol lives here, not in .SignalR.Client
using NotBook.Application.DTOs.Auth;

namespace NotBook.IntegrationTests.Infrastructure
{
    public static class TestClient
    {
        public static async Task<AuthResultDto> GuestLoginAsync(this HttpClient client, string displayName)
        {
            var response = await client.PostAsJsonAsync("/api/auth/guest", new { displayName });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<AuthResultDto>())!;
        }

        public static async Task<AuthResultDto> DevLoginAsync(this HttpClient client, string displayName)
        {
            var response = await client.PostAsJsonAsync("/api/auth/dev-login", new { displayName });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<AuthResultDto>())!;
        }

        public static Task<HttpResponseMessage> CreateSessionAsync(
            this HttpClient client, string token, string? name = "Test", int workDuration = 25, int breakDuration = 5)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/sessions")
            {
                Content = JsonContent.Create(new { name, workDuration, breakDuration })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client.SendAsync(request);
        }

        // WebSockets exercises the real path a browser uses (query-string token,
        // since WebSockets can't carry an Authorization header); LongPolling is a
        // lighter-weight fallback for tests that don't care which transport is used.
        public static async Task<HubConnection> ConnectSessionHubAsync(
            this NotBookApiFactory factory, string token, HttpTransportType transport = HttpTransportType.WebSockets)
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(new Uri(factory.Server.BaseAddress, "hubs/session"), options =>
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                    ConfigureTransport(options, factory, transport, token);
                })
                .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
                .Build();

            await connection.StartAsync();
            return connection;
        }

        public static async Task<HubConnection> ConnectPresenceHubAsync(this NotBookApiFactory factory, Guid visitorId)
        {
            var connection = new HubConnectionBuilder()
                .WithUrl(new Uri(factory.Server.BaseAddress, $"hubs/presence?visitorId={visitorId}"), options =>
                {
                    ConfigureTransport(options, factory, HttpTransportType.LongPolling);
                })
                .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
                .Build();

            await connection.StartAsync();
            return connection;
        }

        private static void ConfigureTransport(
            HttpConnectionOptions options, NotBookApiFactory factory, HttpTransportType transport, string? token = null)
        {
            if (transport == HttpTransportType.WebSockets)
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, ct) =>
                {
                    // Unlike the library's own built-in WebSocket connect path, a
                    // custom WebSocketFactory does NOT get the access token appended
                    // to the URI automatically — this is exactly the query-string-token
                    // step a real browser's WebSocket client performs for us, so it has
                    // to be done by hand here to exercise the same path.
                    var uri = context.Uri;
                    if (token != null)
                    {
                        var separator = uri.Query.Length > 0 ? "&" : "?";
                        uri = new Uri(uri + separator + "access_token=" + Uri.EscapeDataString(token));
                    }

                    return await factory.Server.CreateWebSocketClient().ConnectAsync(uri, ct);
                };
            }
            else
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            }
        }
    }
}

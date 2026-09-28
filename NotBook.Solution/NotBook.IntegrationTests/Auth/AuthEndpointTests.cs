using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NotBook.Application.DTOs.Auth;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Auth
{
    public class AuthEndpointTests : IClassFixture<NotBookApiFactory>
    {
        private readonly NotBookApiFactory _factory;

        public AuthEndpointTests(NotBookApiFactory factory) => _factory = factory;

        [Fact]
        public async Task Config_ReturnsDevLoginEnabled_AndNoGoogleClientId()
        {
            var client = _factory.CreateClient();

            var json = await client.GetFromJsonAsync<JsonElement>("/api/auth/config");

            Assert.True(json.GetProperty("devLoginEnabled").GetBoolean());
            Assert.Equal(JsonValueKind.Null, json.GetProperty("googleClientId").ValueKind);
        }

        [Fact]
        public async Task DevLogin_ThenMe_ReturnsSameAccount()
        {
            var client = _factory.CreateClient();
            var login = await client.DevLoginAsync("Alice-" + Guid.NewGuid().ToString("N")[..8]);
            Assert.False(login.User.IsGuest);

            var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
            var response = await client.SendAsync(request);

            response.EnsureSuccessStatusCode();
            var me = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(login.User.Id.ToString(), me.GetProperty("id").GetString());
        }

        [Fact]
        public async Task DevLogin_TwiceWithSameName_ReturnsSameUserId()
        {
            var client = _factory.CreateClient();
            var name = "Repeat-" + Guid.NewGuid().ToString("N")[..8];

            var first = await client.DevLoginAsync(name);
            var second = await client.DevLoginAsync(name);

            Assert.Equal(first.User.Id, second.User.Id);
        }

        [Fact]
        public async Task GuestLogin_CreateSession_Returns403()
        {
            var client = _factory.CreateClient();
            var guest = await client.GuestLoginAsync("Guest-" + Guid.NewGuid().ToString("N")[..8]);

            var response = await client.CreateSessionAsync(guest.Token);

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task CreateSession_NoToken_Returns401()
        {
            var client = _factory.CreateClient();

            var response = await client.PostAsJsonAsync("/api/sessions", new { name = "x", workDuration = 25, breakDuration = 5 });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task GoogleLogin_FakeToken_CreatesAccount()
        {
            var client = _factory.CreateClient();
            var sub = "sub-" + Guid.NewGuid();

            var response = await client.PostAsJsonAsync("/api/auth/google", new { idToken = $"fake:{sub}:alice@example.com:Alice" });
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<AuthResultDto>();
            Assert.False(result!.User.IsGuest);
            Assert.Equal("Alice", result.User.DisplayName);
        }

        [Fact]
        public async Task GoogleLogin_WithGuestToken_UpgradesInPlace()
        {
            var client = _factory.CreateClient();
            var guest = await client.GuestLoginAsync("TempGuest-" + Guid.NewGuid().ToString("N")[..8]);
            var sub = "sub-" + Guid.NewGuid();

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/google")
            {
                Content = JsonContent.Create(new { idToken = $"fake:{sub}:bob@example.com:Bob" })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", guest.Token);

            var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<AuthResultDto>();
            Assert.Equal(guest.User.Id, result!.User.Id); // same id: an upgrade, not a new account
            Assert.False(result.User.IsGuest);
        }

        [Fact]
        public async Task GoogleLogin_NotConfiguredClient_ButFakeValidatorIsUsed_StillWorks()
        {
            // Sanity check that the test host really did swap in the fake validator
            // (the real one would 400 with "not configured", since Authentication:Google:ClientId is empty).
            var client = _factory.CreateClient();
            var response = await client.PostAsJsonAsync("/api/auth/google", new { idToken = "fake:sub-xyz::" });

            response.EnsureSuccessStatusCode();
        }
    }
}

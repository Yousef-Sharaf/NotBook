using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NotBook.Application.DTOs.Auth;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Auth
{
    public class AuthFlowTests : IClassFixture<NotBookApiFactory>
    {
        private readonly NotBookApiFactory _factory;

        public AuthFlowTests(NotBookApiFactory factory) => _factory = factory;

        private static string UniqueEmail() => $"u{Guid.NewGuid():N}"[..13] + "@example.com";

        private static HttpRequestMessage Authed(HttpMethod method, string url, string token, object? body = null)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null)
                request.Content = JsonContent.Create(body);
            return request;
        }

        private static async Task<(AuthResultDto Result, HttpResponseMessage Response)> RegisterAsync(
            HttpClient client, string email, string password = "Passw0rd!")
        {
            var response = await client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "Ann" });
            response.EnsureSuccessStatusCode();
            return ((await response.Content.ReadFromJsonAsync<AuthResultDto>())!, response);
        }

        private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response) =>
            await response.Content.ReadFromJsonAsync<JsonElement>();

        [Fact]
        public async Task Register_SetsHttpOnlyStrictRefreshCookie_AndBodyHasNoRefreshToken()
        {
            var client = _factory.CreateClient();
            var (result, response) = await RegisterAsync(client, UniqueEmail());

            var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("nb_refresh="));
            Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);

            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("refresh", body, StringComparison.OrdinalIgnoreCase);
            Assert.False(result.User.EmailConfirmed);
        }

        [Fact]
        public async Task Refresh_UsesCookie_RotatesIt_AndLogoutKillsIt()
        {
            var client = _factory.CreateClient(); // keeps cookies between calls, like a browser
            await RegisterAsync(client, UniqueEmail());

            var refreshed = await client.PostAsync("/api/auth/refresh", null);
            refreshed.EnsureSuccessStatusCode();
            var auth = await refreshed.Content.ReadFromJsonAsync<AuthResultDto>();
            Assert.False(string.IsNullOrEmpty(auth!.Token));

            (await client.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();

            var afterLogout = await client.PostAsync("/api/auth/refresh", null);
            Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
        }

        [Fact]
        public async Task LogoutAll_ImmediatelyInvalidatesExistingAccessTokens()
        {
            var client = _factory.CreateClient();
            var (result, _) = await RegisterAsync(client, UniqueEmail());

            (await client.SendAsync(Authed(HttpMethod.Get, "/api/auth/me", result.Token))).EnsureSuccessStatusCode();
            (await client.SendAsync(Authed(HttpMethod.Post, "/api/auth/logout-all", result.Token))).EnsureSuccessStatusCode();

            // Same, not-yet-expired JWT: rejected because its security stamp is stale.
            var after = await client.SendAsync(Authed(HttpMethod.Get, "/api/auth/me", result.Token));
            Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
        }

        [Fact]
        public async Task Login_WrongPasswordFiveTimes_LocksAccount()
        {
            var client = _factory.CreateClient();
            var email = UniqueEmail();
            await RegisterAsync(client, email);

            HttpResponseMessage last = null!;
            for (var i = 0; i < 5; i++)
                last = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong1234" });

            Assert.Equal(HttpStatusCode.Unauthorized, last.StatusCode);
            Assert.Equal("locked_out", (await ProblemAsync(last)).GetProperty("code").GetString());

            var correct = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Passw0rd!" });
            Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
        }

        [Fact]
        public async Task UnconfirmedAccount_CannotCreateSession_UntilEmailConfirmed()
        {
            var client = _factory.CreateClient();
            var (result, _) = await RegisterAsync(client, UniqueEmail());

            var blocked = await client.CreateSessionAsync(result.Token);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);

            var token = _factory.Links.ConfirmationTokenFor(result.User.Id);
            Assert.NotNull(token);
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new { userId = result.User.Id, token })).EnsureSuccessStatusCode();

            // The email_verified claim is baked into the access token: refresh to pick it up.
            var refreshed = await (await client.PostAsync("/api/auth/refresh", null)).Content.ReadFromJsonAsync<AuthResultDto>();
            Assert.True(refreshed!.User.EmailConfirmed);

            var allowed = await client.CreateSessionAsync(refreshed.Token);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        [Fact]
        public async Task ForgotPassword_UnknownEmail_Still202()
        {
            var client = _factory.CreateClient();
            var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "ghost@example.com" });
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        [Fact]
        public async Task ForgotThenReset_NewPasswordWorks_OldSessionIsRevoked()
        {
            var oldDevice = _factory.CreateClient();
            var email = UniqueEmail();
            await RegisterAsync(oldDevice, email);

            var client = _factory.CreateClient();
            (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).EnsureSuccessStatusCode();

            // Emails are sent by a background worker; wait for the link to be generated.
            string? token = null;
            for (var i = 0; i < 50 && token == null; i++)
            {
                token = _factory.Links.ResetTokenFor(email);
                if (token == null) await Task.Delay(50);
            }
            Assert.NotNull(token);

            (await client.PostAsJsonAsync("/api/auth/reset-password",
                new { email, token, newPassword = "N3wPassword" })).EnsureSuccessStatusCode();

            var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "N3wPassword" });
            login.EnsureSuccessStatusCode();

            var oldRefresh = await oldDevice.PostAsync("/api/auth/refresh", null);
            Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);
        }

        [Fact]
        public async Task Validation_Failure_IsConsistentProblemDetails()
        {
            var client = _factory.CreateClient();

            var response = await client.PostAsJsonAsync("/api/auth/register", new { email = "not-an-email", password = "short", displayName = "" });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await ProblemAsync(response);
            Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
            Assert.True(problem.TryGetProperty("traceId", out _));
            var errors = problem.GetProperty("errors");
            Assert.True(errors.TryGetProperty("Email", out _));
            Assert.True(errors.TryGetProperty("Password", out _));
        }

        [Fact]
        public async Task UnknownApiRoute_IsJson404_NotTheSpa()
        {
            var client = _factory.CreateClient();
            var response = await client.GetAsync("/api/does-not-exist");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("not_found", (await ProblemAsync(response)).GetProperty("code").GetString());
        }

        [Fact]
        public async Task Responses_CarrySecurityHeaders()
        {
            var client = _factory.CreateClient();
            var response = await client.GetAsync("/api/auth/config");

            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
            Assert.Contains("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
        }

        [Fact]
        public async Task HealthEndpoints_ReportHealthy()
        {
            var client = _factory.CreateClient();

            var live = await client.GetAsync("/health/live");
            var ready = await client.GetAsync("/health/ready");

            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            Assert.Equal("Healthy", (await ready.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        }

        [Fact]
        public async Task AdminEndpoints_ForbiddenForUsers_AllowedForSeededAdmin()
        {
            var client = _factory.CreateClient();
            var (user, _) = await RegisterAsync(client, UniqueEmail());

            var asUser = await client.SendAsync(Authed(HttpMethod.Get, "/api/admin/users", user.Token));
            Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);

            var adminLogin = await client.PostAsJsonAsync("/api/auth/login",
                new { email = NotBookApiFactory.AdminEmail, password = NotBookApiFactory.AdminPassword });
            var admin = await adminLogin.Content.ReadFromJsonAsync<AuthResultDto>();
            Assert.Equal("Admin", admin!.User.Role);

            var page = await client.SendAsync(Authed(HttpMethod.Get, "/api/admin/users?pageSize=5&sort=-createdAt&isGuest=false", admin.Token));
            page.EnsureSuccessStatusCode();
            var body = await page.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(body.GetProperty("totalCount").GetInt32() >= 2);
            Assert.True(body.GetProperty("items").GetArrayLength() <= 5);
        }

        [Fact]
        public async Task ListEndpoints_RejectUnknownSortField_AndOversizedPages()
        {
            var client = _factory.CreateClient();
            var dev = await client.DevLoginAsync("Lister-" + Guid.NewGuid().ToString("N")[..6]);

            var badSort = await client.SendAsync(Authed(HttpMethod.Get, "/api/sessions/mine?sort=passwordHash", dev.Token));
            Assert.Equal(HttpStatusCode.BadRequest, badSort.StatusCode);
            Assert.Equal("invalid_sort", (await ProblemAsync(badSort)).GetProperty("code").GetString());

            var hugePage = await client.SendAsync(Authed(HttpMethod.Get, "/api/sessions/mine?pageSize=1000", dev.Token));
            Assert.Equal(HttpStatusCode.BadRequest, hugePage.StatusCode);
        }

        [Fact]
        public async Task MySessions_PagedFilteredAndSearchable()
        {
            var client = _factory.CreateClient();
            var dev = await client.DevLoginAsync("Pager-" + Guid.NewGuid().ToString("N")[..6]);

            foreach (var name in new[] { "Alpha", "Beta", "Gamma" })
                (await client.CreateSessionAsync(dev.Token, name)).EnsureSuccessStatusCode();

            var page = await (await client.SendAsync(Authed(HttpMethod.Get,
                "/api/sessions/mine?pageSize=2&page=1&sort=name", dev.Token))).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
            Assert.Equal(2, page.GetProperty("totalPages").GetInt32());
            Assert.Equal("Alpha", page.GetProperty("items")[0].GetProperty("name").GetString());

            var search = await (await client.SendAsync(Authed(HttpMethod.Get,
                "/api/sessions/mine?search=amm&status=Active", dev.Token))).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, search.GetProperty("totalCount").GetInt32());
        }

        [Fact]
        public async Task Timestamps_ReadBackFromDatabase_AreSerializedAsUtc()
        {
            // SQLite drops DateTimeKind; without the UTC converter these would lack the
            // "Z" and browsers would shift them into local time.
            var client = _factory.CreateClient();
            var dev = await client.DevLoginAsync("Utc-" + Guid.NewGuid().ToString("N")[..6]);
            (await client.CreateSessionAsync(dev.Token, "Clock")).EnsureSuccessStatusCode();

            var page = await (await client.SendAsync(Authed(HttpMethod.Get, "/api/sessions/mine", dev.Token)))
                .Content.ReadFromJsonAsync<JsonElement>();
            var createdAt = page.GetProperty("items")[0].GetProperty("createdAt").GetString();
            Assert.EndsWith("Z", createdAt);
        }
    }
}

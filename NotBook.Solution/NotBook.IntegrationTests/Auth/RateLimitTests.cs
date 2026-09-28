using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Auth
{
    public class TightRateLimitFactory : NotBookApiFactory
    {
        protected override int AuthRateLimitPerMinute => 3;
    }

    public class RateLimitTests : IClassFixture<TightRateLimitFactory>
    {
        private readonly TightRateLimitFactory _factory;

        public RateLimitTests(TightRateLimitFactory factory) => _factory = factory;

        [Fact]
        public async Task AuthEndpoints_ReturnProblem429_WithRetryAfter_OnceOverTheLimit()
        {
            var client = _factory.CreateClient();

            HttpResponseMessage? response = null;
            for (var i = 0; i < 4; i++)
                response = await client.PostAsJsonAsync("/api/auth/login", new { email = "x@example.com", password = "Wrong1234" });

            Assert.Equal(HttpStatusCode.TooManyRequests, response!.StatusCode);
            Assert.True(response.Headers.Contains("Retry-After"));
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("rate_limited", problem.GetProperty("code").GetString());
        }
    }
}

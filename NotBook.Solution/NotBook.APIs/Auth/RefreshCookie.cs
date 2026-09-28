using Microsoft.Extensions.Options;
using NotBook.Application.Auth;

namespace NotBook.APIs.Auth
{
    public class RefreshCookieOptions
    {
        public string Name { get; set; } = "nb_refresh";
        // Must be true anywhere served over HTTPS (i.e. production). Development sets it
        // false because the Angular dev proxy is plain http://localhost.
        public bool Secure { get; set; } = true;
    }

    // The refresh token never touches JavaScript: HttpOnly (no XSS theft), SameSite=Strict
    // (never sent on cross-site requests, which is what makes cookie-authenticated
    // /refresh and /logout CSRF-safe), and scoped to /api/auth so it isn't attached to
    // every other API call. This requires the SPA and API to share an origin — true for
    // the dev proxy and for the single-container production image.
    public class RefreshCookie
    {
        private const string CookiePath = "/api/auth";
        private readonly RefreshCookieOptions _options;

        public RefreshCookie(IOptions<RefreshCookieOptions> options)
        {
            _options = options.Value;
        }

        public string? Read(HttpRequest request) =>
            request.Cookies.TryGetValue(_options.Name, out var value) && !string.IsNullOrEmpty(value) ? value : null;

        public void Write(HttpResponse response, string token, DateTime expiresAtUtc) =>
            response.Cookies.Append(_options.Name, token, Build(expiresAtUtc));

        public void Clear(HttpResponse response) =>
            response.Cookies.Delete(_options.Name, Build(DateTime.UnixEpoch));

        private CookieOptions Build(DateTime expiresAtUtc) => new()
        {
            HttpOnly = true,
            Secure = _options.Secure,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = expiresAtUtc,
            IsEssential = true
        };
    }

    public static class HttpContextExtensions
    {
        // RemoteIpAddress is the real client IP once UseForwardedHeaders has run behind a
        // trusted reverse proxy (see Program.cs).
        public static ClientInfo GetClientInfo(this HttpContext context) => new(
            context.Connection.RemoteIpAddress?.ToString(),
            context.Request.Headers.UserAgent.ToString());
    }
}

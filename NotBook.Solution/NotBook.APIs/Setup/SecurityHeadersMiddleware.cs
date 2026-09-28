namespace NotBook.APIs.Setup
{
    // Baseline hardening headers on every response. The CSP allows only same-origin
    // code plus Google Identity Services (the only third party the SPA talks to), and
    // Google Fonts for the typeface/icons. HSTS is added separately by UseHsts() in
    // production, since it must never be sent over plain-HTTP development.
    public class SecurityHeadersMiddleware
    {
        private const string ContentSecurityPolicy =
            "default-src 'self'; " +
            "script-src 'self' https://accounts.google.com/gsi/client; " +
            // Angular emits component styles inline, and GIS injects its own stylesheet.
            "style-src 'self' 'unsafe-inline' https://accounts.google.com/gsi/style https://fonts.googleapis.com; " +
            "font-src 'self' https://fonts.gstatic.com; " +
            "img-src 'self' data: https:; " +
            "connect-src 'self' ws: wss: https://accounts.google.com/gsi/; " +
            "frame-src https://accounts.google.com/gsi/; " +
            "frame-ancestors 'none'; " +
            "base-uri 'self'; " +
            "form-action 'self'; " +
            "object-src 'none'";

        private readonly RequestDelegate _next;

        public SecurityHeadersMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public Task InvokeAsync(HttpContext context)
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                // "allow-popups" keeps the Google sign-in popup working.
                headers["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";

                // The interactive API docs load their own scripts; keep CSP off that page.
                if (!context.Request.Path.StartsWithSegments("/scalar"))
                    headers["Content-Security-Policy"] = ContentSecurityPolicy;

                return Task.CompletedTask;
            });

            return _next(context);
        }
    }
}

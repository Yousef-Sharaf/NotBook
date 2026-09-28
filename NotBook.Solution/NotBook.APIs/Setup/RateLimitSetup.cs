using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using NotBook.APIs.Auth;

namespace NotBook.APIs.Setup
{
    public class RateLimitSettings
    {
        // Login/register/forgot/reset/guest/google, per client IP.
        public int AuthPerMinute { get; set; } = 10;
        // Token refresh, per client IP (several tabs refresh independently).
        public int RefreshPerMinute { get; set; } = 30;
        // Every /api request, per signed-in user (or per IP when anonymous).
        public int GlobalPerMinute { get; set; } = 300;
    }

    public static class RateLimitSetup
    {
        public const string AuthPolicy = "auth";
        public const string RefreshPolicy = "refresh";

        public static IServiceCollection AddNotBookRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<RateLimitSettings>(configuration.GetSection("RateLimiting"));
            services.AddRateLimiter(_ => { });

            // Configured lazily so limits come from the final configuration (including
            // test-host overrides), not a snapshot taken at registration time.
            services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitSettings>>((options, settingsAccessor) =>
            {
                var settings = settingsAccessor.Value;
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = async (context, ct) =>
                {
                    var http = context.HttpContext;
                    if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                        http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

                    http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                    {
                        HttpContext = http,
                        ProblemDetails =
                        {
                            Status = StatusCodes.Status429TooManyRequests,
                            Title = "Too many requests",
                            Detail = "You're doing that too often. Please wait a moment and try again.",
                            Extensions = { ["code"] = "rate_limited" }
                        }
                    });
                };

                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                {
                    // Static files, health checks and SignalR traffic aren't throttled here.
                    if (!http.Request.Path.StartsWithSegments("/api"))
                        return RateLimitPartition.GetNoLimiter("unlimited");

                    var key = http.User.TryGetUserId()?.ToString() ?? "ip:" + ClientIp(http);
                    return RateLimitPartition.GetFixedWindowLimiter(key, _ => Window(settings.GlobalPerMinute));
                });

                options.AddPolicy(AuthPolicy, http =>
                    RateLimitPartition.GetFixedWindowLimiter("auth:" + ClientIp(http), _ => Window(settings.AuthPerMinute)));

                options.AddPolicy(RefreshPolicy, http =>
                    RateLimitPartition.GetFixedWindowLimiter("refresh:" + ClientIp(http), _ => Window(settings.RefreshPerMinute)));
            });

            return services;
        }

        private static FixedWindowRateLimiterOptions Window(int permitsPerMinute) => new()
        {
            PermitLimit = permitsPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        };

        private static string ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}

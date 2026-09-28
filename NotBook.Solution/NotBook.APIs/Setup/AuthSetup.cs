using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NotBook.APIs.Auth;
using NotBook.Application.Auth;
using NotBook.Domain.Entities;
using NotBook.Infrastructure.Auth;

namespace NotBook.APIs.Setup
{
    public static class AuthSetup
    {
        public static IServiceCollection AddNotBookAuthentication(
            this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        {
            services.AddOptions<JwtOptions>()
                .Bind(configuration.GetSection("Jwt"))
                .PostConfigure<ILoggerFactory>((o, loggers) =>
                {
                    // No signing key is ever committed. In Development only, fall back to a
                    // random per-process key: access tokens then die on restart, which is
                    // harmless because the client silently refreshes (refresh tokens live
                    // in the database, not in the key).
                    if (string.IsNullOrWhiteSpace(o.SigningKey) && environment.IsDevelopment())
                    {
                        o.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
                        loggers.CreateLogger("NotBook.Auth").LogWarning(
                            "Jwt:SigningKey is not set; using a random development key for this process.");
                    }
                })
                .Validate(o => Encoding.UTF8.GetByteCount(o.SigningKey) >= 32,
                    "Jwt:SigningKey must be set (Jwt__SigningKey environment variable) to at least 32 bytes.")
                .Validate(o => o.AccessTokenMinutes is >= 1 and <= 60,
                    "Jwt:AccessTokenMinutes must be between 1 and 60.")
                .ValidateOnStart();

            services.AddOptions<GoogleAuthOptions>()
                .Bind(configuration.GetSection("Authentication:Google"));

            services.AddMemoryCache();
            services.AddSingleton<SecurityStampValidator>();
            services.AddSingleton<ISecurityStampInvalidator>(sp => sp.GetRequiredService<SecurityStampValidator>());

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer();

            // Configured lazily (via the options pattern) rather than inline in
            // AddJwtBearer(o => ...), so config overrides (tests, PostConfigure above)
            // are picked up instead of a value captured at startup.
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<JwtOptions>>((bearerOptions, jwtOptionsAccessor) =>
                {
                    var jwt = jwtOptionsAccessor.Value;

                    bearerOptions.MapInboundClaims = false;
                    bearerOptions.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = jwt.Issuer,
                        ValidAudience = jwt.Audience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateIssuerSigningKey = true,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        NameClaimType = NotBookClaimTypes.Name,
                        RoleClaimType = NotBookClaimTypes.Role
                    };

                    bearerOptions.Events = new JwtBearerEvents
                    {
                        // Browsers cannot set headers on WebSocket/SSE requests, so the
                        // SignalR client sends the token as ?access_token=... instead.
                        // Only honored on hub paths, never on REST endpoints.
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"];
                            if (!string.IsNullOrEmpty(accessToken) &&
                                context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                            {
                                context.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        },

                        OnTokenValidated = async context =>
                        {
                            var principal = context.Principal!;
                            var validator = context.HttpContext.RequestServices.GetRequiredService<SecurityStampValidator>();

                            if (principal.TryGetUserId() is not { } userId ||
                                !await validator.IsValidAsync(userId, principal.FindFirst(NotBookClaimTypes.Stamp)?.Value))
                            {
                                context.Fail("Token was revoked.");
                            }
                        }
                    };
                });

            services.AddAuthorizationBuilder()
                .AddPolicy(NotBookPolicies.Account, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireClaim(NotBookClaimTypes.IsGuest, "false"))
                .AddPolicy(NotBookPolicies.VerifiedAccount, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireClaim(NotBookClaimTypes.IsGuest, "false")
                    .RequireClaim(NotBookClaimTypes.EmailVerified, "true"))
                .AddPolicy(NotBookPolicies.Admin, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireRole(UserRoles.Admin));

            return services;
        }
    }
}

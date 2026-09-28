using Microsoft.EntityFrameworkCore;
using NotBook.APIs.Auth;
using NotBook.APIs.BackgroundServices;
using NotBook.APIs.Hubs;
using NotBook.Application.Auth;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Application.Presence;
using NotBook.Application.Services;
using NotBook.Application.Sessions;
using NotBook.Infrastructure.Auth;
using NotBook.Infrastructure.Data;
using NotBook.Infrastructure.Email;
using NotBook.Infrastructure.Repository;
using NotBook.Infrastructure.Sessions;

namespace NotBook.APIs.Setup
{
    public static class ServiceRegistration
    {
        public static IServiceCollection AddNotBookServices(this IServiceCollection services, IConfiguration configuration)
        {
            // --- Options ---
            services.Configure<RefreshCookieOptions>(configuration.GetSection("Auth:RefreshCookie"));
            services.AddOptions<EmailOptions>()
                .Bind(configuration.GetSection("Email"))
                .Validate(o => !o.IsConfigured || !string.IsNullOrWhiteSpace(o.FromAddress),
                    "Email:FromAddress is required when Email:Host is set.")
                .ValidateOnStart();
            // Fail fast rather than email out broken, relative confirmation/reset links.
            services.AddOptions<AppOptions>()
                .Bind(configuration.GetSection("App"))
                .Validate(o => Uri.TryCreate(o.PublicUrl, UriKind.Absolute, out _),
                    "App:PublicUrl must be the absolute URL the site is served from (App__PublicUrl).")
                .ValidateOnStart();
            services.Configure<SeedOptions>(configuration.GetSection("Seed"));

            // --- The app clock (see AppClock.cs) ---
            services.AddKeyedSingleton<TimeProvider>(AppClock.Key, TimeProvider.System);

            // --- Persistence ---
            services.AddSingleton(_ => new AuditInterceptor(TimeProvider.System));
            // Connection string read lazily from IConfiguration, so an integration-test
            // host can swap it after this line runs.
            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                options.UseSqlite(sp.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection"));
                options.AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
            });

            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<ISessionRepository, SessionRepository>();
            services.AddScoped<IFocusRecordRepository, FocusRecordRepository>();
            services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
            services.AddScoped<IUserTokenRepository, UserTokenRepository>();

            // --- Auth building blocks ---
            services.AddSingleton<IPasswordService, PasswordService>();
            services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
            services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
            services.AddSingleton<RefreshCookie>();

            // --- Email ---
            services.AddSingleton<EmailQueue>();
            services.AddSingleton<IEmailQueue>(sp => sp.GetRequiredService<EmailQueue>());
            services.AddSingleton<IAppLinkBuilder, AppLinkBuilder>();
            var emailConfigured = configuration.GetSection("Email").Get<EmailOptions>()?.IsConfigured == true;
            if (emailConfigured)
                services.AddSingleton<IEmailSender, SmtpEmailSender>();
            else
                services.AddSingleton<IEmailSender, LoggingEmailSender>();

            // --- Application services ---
            // Services that read the time get the keyed app clock injected explicitly;
            // Application classes take a plain TimeProvider and never see the APIs-layer key.
            services.AddScoped<ISessionService, SessionService>();
            services.AddScoped<IStatsService, StatsService>();
            services.AddScoped<ITokenService>(sp => WithAppClock<TokenService>(sp));
            services.AddScoped<IAccountService>(sp => WithAppClock<AccountService>(sp));
            services.AddScoped<IAuthService>(sp => WithAppClock<AuthService>(sp));
            services.AddScoped<IAdminService>(sp => WithAppClock<AdminService>(sp));
            services.AddScoped<IGuestCleanupService>(sp => WithAppClock<GuestCleanupService>(sp));

            // --- Real-time ---
            services.AddSingleton<ISessionNotifier, SignalRSessionNotifier>();
            services.AddSingleton<ILiveSessionStore, LiveSessionStore>();
            services.AddSingleton<ILiveSessionRegistry>(sp => WithAppClock<LiveSessionRegistry>(sp));
            services.AddSingleton<IPresenceTracker, PresenceTracker>();
            services.AddSingleton<IPresenceNotifier, SignalRPresenceNotifier>();

            // --- Background work ---
            services.AddHostedService<SessionTickerService>();
            services.AddHostedService<GuestCleanupWorker>();
            services.AddHostedService<EmailDispatchWorker>();

            return services;
        }

        private static T WithAppClock<T>(IServiceProvider sp) =>
            ActivatorUtilities.CreateInstance<T>(sp, sp.GetRequiredKeyedService<TimeProvider>(AppClock.Key));
    }
}

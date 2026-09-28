using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using NotBook.APIs;
using NotBook.APIs.Setup;
using NotBook.Application.Auth;

namespace NotBook.IntegrationTests.Infrastructure
{
    // One instance = one isolated in-memory SQLite database + one fake app clock.
    // Use IClassFixture<NotBookApiFactory> so each test class gets its own of both;
    // don't share a factory between a class that advances the clock and one that
    // assumes a fresh one.
    public class NotBookApiFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _keepAliveConnection;

        public FakeTimeProvider Clock { get; }
        public RecordingLinkBuilder Links { get; } = new();

        // Every test in a class shares one "IP", so real limits would trip across tests.
        // RateLimitTests uses its own factory subclass with tight limits instead.
        protected virtual int AuthRateLimitPerMinute => 10_000;

        public NotBookApiFactory()
        {
            // A named, shared-cache in-memory database that lives as long as this
            // connection stays open — the app's own DbContext connections attach to
            // the same database via the identical connection string.
            var dbName = $"nb-{Guid.NewGuid():N}";
            _keepAliveConnection = new SqliteConnection($"Data Source=file:{dbName}?mode=memory&cache=shared");
            _keepAliveConnection.Open();

            Clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Keeps auto-migrate, dev-login, and the random dev JWT signing key active.
            builder.UseEnvironment("Development");

            builder.UseSetting("ConnectionStrings:DefaultConnection", _keepAliveConnection.ConnectionString);
            builder.UseSetting("Seed:DemoData", "false");
            builder.UseSetting("Seed:AdminEmail", AdminEmail);
            builder.UseSetting("Seed:AdminPassword", AdminPassword);
            builder.UseSetting("RateLimiting:AuthPerMinute", AuthRateLimitPerMinute.ToString());
            builder.UseSetting("RateLimiting:RefreshPerMinute", "10000");
            builder.UseSetting("RateLimiting:GlobalPerMinute", "10000");

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IGoogleTokenValidator>();
                services.AddSingleton<IGoogleTokenValidator, FakeGoogleTokenValidator>();

                services.RemoveAll<IAppLinkBuilder>();
                services.AddSingleton<IAppLinkBuilder>(Links);

                var keyedClockDescriptor = services.FirstOrDefault(sd =>
                    sd.ServiceType == typeof(TimeProvider) && sd.IsKeyedService && Equals(sd.ServiceKey, AppClock.Key));
                if (keyedClockDescriptor != null)
                    services.Remove(keyedClockDescriptor);

                // Must start at "now", not the default year-2000 epoch: AuthService,
                // the registry, etc. compare it against real-world timestamps.
                services.AddKeyedSingleton<TimeProvider>(AppClock.Key, Clock);
            });
        }

        public const string AdminEmail = "admin@notbook.test";
        public const string AdminPassword = "Adm1nPassword";

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                _keepAliveConnection.Dispose();
        }
    }

    public class RecordingLinkBuilder : IAppLinkBuilder
    {
        private readonly object _lock = new();
        private readonly Dictionary<Guid, string> _confirmationTokens = new();
        private readonly Dictionary<string, string> _resetTokens = new(StringComparer.OrdinalIgnoreCase);

        public string EmailConfirmation(Guid userId, string token)
        {
            lock (_lock) _confirmationTokens[userId] = token;
            return $"http://test/confirm-email?userId={userId}&token={token}";
        }

        public string PasswordReset(string email, string token)
        {
            lock (_lock) _resetTokens[email] = token;
            return $"http://test/reset-password?email={email}&token={token}";
        }

        public string? ConfirmationTokenFor(Guid userId)
        {
            lock (_lock) return _confirmationTokens.GetValueOrDefault(userId);
        }

        public string? ResetTokenFor(string email)
        {
            lock (_lock) return _resetTokens.GetValueOrDefault(email);
        }
    }
}

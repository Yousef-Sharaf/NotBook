using NotBook.APIs.Setup;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;

namespace NotBook.APIs.BackgroundServices
{
    // Runs once shortly after startup (so a long-lived process doesn't wait a full day
    // for its first pass), then every 24 hours. IGuestCleanupService is scoped (it
    // depends on the scoped IUserRepository), so each run gets its own DI scope.
    public class GuestCleanupWorker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly TimeProvider _clock;
        private readonly ILogger<GuestCleanupWorker> _logger;

        public GuestCleanupWorker(
            IServiceScopeFactory scopeFactory,
            [FromKeyedServices(AppClock.Key)] TimeProvider clock,
            ILogger<GuestCleanupWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Interval, _clock);

            await RunOnceAsync(stoppingToken);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunOnceAsync(stoppingToken);
            }
        }

        private async Task RunOnceAsync(CancellationToken ct)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var cleanup = scope.ServiceProvider.GetRequiredService<IGuestCleanupService>();
                await cleanup.CleanupAsync(ct);

                // Expired refresh tokens are dead weight; a week of slack keeps recent
                // ones around for reuse-detection forensics in the logs.
                var refreshTokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenRepository>();
                var purged = await refreshTokens.DeleteExpiredAsync(_clock.GetUtcNow().UtcDateTime.AddDays(-7));
                if (purged > 0)
                    _logger.LogInformation("Purged {Count} expired refresh tokens", purged);
            }
            catch (Exception ex)
            {
                // A single failed run must never stop future runs.
                _logger.LogError(ex, "Guest cleanup run failed");
            }
        }
    }
}

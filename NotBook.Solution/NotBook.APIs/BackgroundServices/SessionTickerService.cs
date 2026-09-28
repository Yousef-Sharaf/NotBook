using NotBook.APIs.Setup;
using NotBook.Application.Presence;
using NotBook.Application.Sessions;

namespace NotBook.APIs.BackgroundServices
{
    // One steady 1-second tick drives every time-based effect in the app: expiring
    // grace periods, (from M4) flipping Work/Break phases, and throttled presence
    // broadcasts. Keeping it all in one place means there's one thing to reason about
    // for "how fresh is the state clients see".
    public class SessionTickerService : BackgroundService
    {
        private readonly ILiveSessionRegistry _registry;
        private readonly IPresenceTracker _presenceTracker;
        private readonly IPresenceNotifier _presenceNotifier;
        private readonly TimeProvider _clock;
        private readonly ILogger<SessionTickerService> _logger;

        public SessionTickerService(
            ILiveSessionRegistry registry,
            IPresenceTracker presenceTracker,
            IPresenceNotifier presenceNotifier,
            [FromKeyedServices(AppClock.Key)] TimeProvider clock,
            ILogger<SessionTickerService> logger)
        {
            _registry = registry;
            _presenceTracker = presenceTracker;
            _presenceNotifier = presenceNotifier;
            _clock = clock;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), _clock);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await _registry.TickAsync(stoppingToken);

                    if (_presenceTracker.TryTakeBroadcast(_clock.GetUtcNow(), _registry.CountUsersInSessions(), out var counts))
                        await _presenceNotifier.CountsChangedAsync(counts);
                }
                catch (Exception ex)
                {
                    // A single bad tick must never stop future ticks — that would
                    // silently freeze every grace period, timer, and presence update.
                    _logger.LogError(ex, "Session ticker iteration failed");
                }
            }
        }
    }
}

using Microsoft.Extensions.Logging;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Application.Sessions;

namespace NotBook.Application.Services
{
    public class GuestCleanupService : IGuestCleanupService
    {
        private static readonly TimeSpan RetentionPeriod = TimeSpan.FromDays(30);

        private readonly IUserRepository _userRepository;
        private readonly ILiveSessionRegistry _registry;
        private readonly TimeProvider _clock;
        private readonly ILogger<GuestCleanupService> _logger;

        public GuestCleanupService(
            IUserRepository userRepository,
            ILiveSessionRegistry registry,
            TimeProvider clock,
            ILogger<GuestCleanupService> logger)
        {
            _userRepository = userRepository;
            _registry = registry;
            _clock = clock;
            _logger = logger;
        }

        public async Task<int> CleanupAsync(CancellationToken ct)
        {
            var cutoff = _clock.GetUtcNow().UtcDateTime - RetentionPeriod;

            var staleIds = await _userRepository.GetStaleGuestIdsAsync(cutoff);
            if (staleIds.Count == 0)
                return 0;

            // A guest can look stale by LastSeenAtUtc (no /me refresh in a while) while
            // still being live right now — never delete out from under an active session.
            var toDelete = staleIds.Where(id => !_registry.IsUserLive(id)).ToList();
            if (toDelete.Count == 0)
                return 0;

            var deleted = await _userRepository.DeleteGuestsAsync(toDelete);
            if (deleted > 0)
                _logger.LogInformation("[GUEST CLEANUP] Deleted {Count} stale guest accounts", deleted);

            return deleted;
        }
    }
}

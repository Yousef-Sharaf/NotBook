using Microsoft.Extensions.Caching.Memory;
using NotBook.Application.Auth;
using NotBook.Application.IRepositories;

namespace NotBook.APIs.Auth
{
    // Access tokens are stateless, so on their own they'd stay valid for their full
    // lifetime after "log out everywhere" or a password change. Each token carries the
    // user's SecurityStamp at issue time; this compares it with the current stamp
    // (cached briefly, so it's not a DB hit per request) and rejects stale tokens.
    public class SecurityStampValidator : ISecurityStampInvalidator
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

        private readonly IMemoryCache _cache;
        private readonly IServiceScopeFactory _scopeFactory;

        public SecurityStampValidator(IMemoryCache cache, IServiceScopeFactory scopeFactory)
        {
            _cache = cache;
            _scopeFactory = scopeFactory;
        }

        public async Task<bool> IsValidAsync(Guid userId, string? stamp)
        {
            if (string.IsNullOrEmpty(stamp))
                return false;

            var current = await _cache.GetOrCreateAsync(Key(userId), async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                using var scope = _scopeFactory.CreateScope();
                var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
                return (await users.GetByIdAsync(userId))?.SecurityStamp;
            });

            return current != null && string.Equals(current, stamp, StringComparison.Ordinal);
        }

        public void Invalidate(Guid userId) => _cache.Remove(Key(userId));

        private static string Key(Guid userId) => $"stamp:{userId}";
    }
}

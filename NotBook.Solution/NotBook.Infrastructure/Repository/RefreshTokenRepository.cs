using Microsoft.EntityFrameworkCore;
using NotBook.Application.IRepositories;
using NotBook.Domain.Entities;
using NotBook.Infrastructure.Data;

namespace NotBook.Infrastructure.Repository
{
    public class RefreshTokenRepository : IRefreshTokenRepository
    {
        private readonly AppDbContext _context;

        public RefreshTokenRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<RefreshToken?> GetByHashAsync(string tokenHash)
        {
            // Unique index on TokenHash; the Include avoids a second round trip for the user.
            return _context.RefreshTokens
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash);
        }

        public async Task AddAsync(RefreshToken token)
        {
            await _context.RefreshTokens.AddAsync(token);
        }

        public Task<int> RevokeFamilyAsync(Guid familyId, string reason, DateTime nowUtc)
        {
            return _context.RefreshTokens
                .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.RevokedAtUtc, nowUtc)
                    .SetProperty(t => t.RevokedReason, reason)
                    .SetProperty(t => t.UpdatedAt, nowUtc));
        }

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, DateTime nowUtc)
        {
            return _context.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.RevokedAtUtc, nowUtc)
                    .SetProperty(t => t.RevokedReason, reason)
                    .SetProperty(t => t.UpdatedAt, nowUtc));
        }

        public Task<int> DeleteExpiredAsync(DateTime olderThanUtc)
        {
            return _context.RefreshTokens
                .Where(t => t.ExpiresAtUtc < olderThanUtc)
                .ExecuteDeleteAsync();
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }
    }
}

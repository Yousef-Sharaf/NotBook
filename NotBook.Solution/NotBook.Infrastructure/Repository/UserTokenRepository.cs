using Microsoft.EntityFrameworkCore;
using NotBook.Application.IRepositories;
using NotBook.Domain.Entities;
using NotBook.Infrastructure.Data;

namespace NotBook.Infrastructure.Repository
{
    public class UserTokenRepository : IUserTokenRepository
    {
        private readonly AppDbContext _context;

        public UserTokenRepository(AppDbContext context)
        {
            _context = context;
        }

        public Task<UserToken?> GetUsableAsync(Guid userId, UserTokenPurpose purpose, string tokenHash, DateTime nowUtc)
        {
            return _context.UserTokens.FirstOrDefaultAsync(t =>
                t.UserId == userId &&
                t.Purpose == purpose &&
                t.TokenHash == tokenHash &&
                t.ConsumedAtUtc == null &&
                t.ExpiresAtUtc > nowUtc);
        }

        public async Task AddAsync(UserToken token)
        {
            await _context.UserTokens.AddAsync(token);
        }

        public Task<int> InvalidateAllAsync(Guid userId, UserTokenPurpose purpose, DateTime nowUtc)
        {
            return _context.UserTokens
                .Where(t => t.UserId == userId && t.Purpose == purpose && t.ConsumedAtUtc == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.ConsumedAtUtc, nowUtc)
                    .SetProperty(t => t.UpdatedAt, nowUtc));
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }
    }
}

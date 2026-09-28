using NotBook.Domain.Entities;

namespace NotBook.Application.IRepositories
{
    public interface IRefreshTokenRepository
    {
        // Includes the owning User.
        Task<RefreshToken?> GetByHashAsync(string tokenHash);
        Task AddAsync(RefreshToken token);
        Task<int> RevokeFamilyAsync(Guid familyId, string reason, DateTime nowUtc);
        Task<int> RevokeAllForUserAsync(Guid userId, string reason, DateTime nowUtc);
        Task<int> DeleteExpiredAsync(DateTime olderThanUtc);
        Task SaveChangesAsync();
    }
}

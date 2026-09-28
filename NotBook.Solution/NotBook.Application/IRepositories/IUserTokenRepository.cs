using NotBook.Domain.Entities;

namespace NotBook.Application.IRepositories
{
    public interface IUserTokenRepository
    {
        Task<UserToken?> GetUsableAsync(Guid userId, UserTokenPurpose purpose, string tokenHash, DateTime nowUtc);
        Task AddAsync(UserToken token);

        // Marks every outstanding token of this purpose as consumed, so only the most
        // recently emailed link can ever work.
        Task<int> InvalidateAllAsync(Guid userId, UserTokenPurpose purpose, DateTime nowUtc);
        Task SaveChangesAsync();
    }
}

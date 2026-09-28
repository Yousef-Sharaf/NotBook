using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Domain.Entities;

namespace NotBook.Application.IRepositories
{
    public interface IUserRepository
    {
        Task<User?> GetByIdAsync(Guid id);
        Task<User?> GetByGoogleSubjectAsync(string googleSubject);
        Task<User?> GetByNormalizedEmailAsync(string normalizedEmail);
        Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail);
        Task<int> CountByRoleAsync(string role);
        Task AddAsync(User user);
        Task SaveChangesAsync();

        Task<PagedResult<AdminUserDto>> SearchAsync(UserListQuery query, SortSpec sort, DateTime nowUtc);

        // Guests whose LastSeenAtUtc (or CreatedAt, if they never got a /me refresh)
        // is older than cutoffUtc. Callers filter out anyone currently live before deleting.
        Task<List<Guid>> GetStaleGuestIdsAsync(DateTime cutoffUtc);

        // Deletes the given users and everything that hangs off them, in one transaction.
        // Explicit rather than relying on FK cascades, which ExecuteDelete bypasses at
        // the change-tracker level and which some databases refuse to configure.
        Task<int> DeleteGuestsAsync(IReadOnlyCollection<Guid> userIds);
    }
}

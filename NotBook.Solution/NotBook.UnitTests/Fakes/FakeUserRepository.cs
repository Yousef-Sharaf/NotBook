using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IRepositories;
using NotBook.Domain.Entities;

namespace NotBook.UnitTests.Fakes
{
    public class FakeUserRepository : IUserRepository
    {
        private readonly Dictionary<Guid, User> _usersById = new();

        public IReadOnlyCollection<User> All => _usersById.Values;

        public Task<User?> GetByIdAsync(Guid id)
        {
            _usersById.TryGetValue(id, out var user);
            return Task.FromResult(user);
        }

        public Task<User?> GetByGoogleSubjectAsync(string googleSubject) =>
            Task.FromResult(_usersById.Values.FirstOrDefault(u => u.GoogleSubject == googleSubject));

        public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail) =>
            Task.FromResult(_usersById.Values.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));

        public Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail) =>
            Task.FromResult(_usersById.Values.Any(u => u.NormalizedEmail == normalizedEmail));

        public Task<int> CountByRoleAsync(string role) =>
            Task.FromResult(_usersById.Values.Count(u => u.Role == role));

        public Task AddAsync(User user)
        {
            // Mimics EF's client-side Guid generation on insert, so callers can read
            // user.Id right after AddAsync the same way they can with the real repo.
            if (user.Id == Guid.Empty)
                user.Id = Guid.NewGuid();

            _usersById[user.Id] = user;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync() => Task.CompletedTask;

        public Task<PagedResult<AdminUserDto>> SearchAsync(UserListQuery query, SortSpec sort, DateTime nowUtc) =>
            throw new NotSupportedException("Covered by integration tests against a real database.");

        public Task<List<Guid>> GetStaleGuestIdsAsync(DateTime cutoffUtc)
        {
            var ids = _usersById.Values
                .Where(u => u.IsGuest && (u.LastSeenAtUtc ?? u.CreatedAt) < cutoffUtc)
                .Select(u => u.Id)
                .ToList();
            return Task.FromResult(ids);
        }

        public Task<int> DeleteGuestsAsync(IReadOnlyCollection<Guid> userIds)
        {
            var count = userIds.Count(id => _usersById.Remove(id));
            return Task.FromResult(count);
        }
    }
}

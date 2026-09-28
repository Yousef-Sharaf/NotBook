using Microsoft.EntityFrameworkCore;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IRepositories;
using NotBook.Domain.Entities;
using NotBook.Infrastructure.Data;

namespace NotBook.Infrastructure.Repository
{
    public class UserRepository : IUserRepository
    {
        private readonly AppDbContext _context;

        public UserRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<User?> GetByIdAsync(Guid id)
        {
            return await _context.Users.FindAsync(id);
        }

        public async Task<User?> GetByGoogleSubjectAsync(string googleSubject)
        {
            return await _context.Users.FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject);
        }

        public async Task<User?> GetByNormalizedEmailAsync(string normalizedEmail)
        {
            return await _context.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail);
        }

        public Task<bool> ExistsByNormalizedEmailAsync(string normalizedEmail)
        {
            return _context.Users.AnyAsync(u => u.NormalizedEmail == normalizedEmail);
        }

        public Task<int> CountByRoleAsync(string role)
        {
            return _context.Users.CountAsync(u => u.Role == role);
        }

        public async Task AddAsync(User user)
        {
            await _context.Users.AddAsync(user);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }

        public Task<PagedResult<AdminUserDto>> SearchAsync(UserListQuery query, SortSpec sort, DateTime nowUtc)
        {
            var users = _context.Users.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var pattern = QueryExtensions.ContainsPattern(query.Search);
                users = users.Where(u =>
                    EF.Functions.Like(u.Username, pattern, QueryExtensions.LikeEscape) ||
                    (u.Email != null && EF.Functions.Like(u.Email, pattern, QueryExtensions.LikeEscape)));
            }

            if (query.IsGuest is { } isGuest)
                users = users.Where(u => u.IsGuest == isGuest);

            if (query.Role != null)
                users = users.Where(u => u.Role == query.Role);

            if (query.Locked is { } locked)
                users = locked
                    ? users.Where(u => u.LockoutEndUtc != null && u.LockoutEndUtc > nowUtc)
                    : users.Where(u => u.LockoutEndUtc == null || u.LockoutEndUtc <= nowUtc);

            var ordered = sort.Field switch
            {
                "displayName" => users.OrderByDirection(u => u.Username, sort.Descending),
                "lastSeen" => users.OrderByDirection(u => u.LastSeenAtUtc, sort.Descending),
                _ => users.OrderByDirection(u => u.CreatedAt, sort.Descending)
            };

            return ordered
                .ThenBy(u => u.Id) // stable paging when the sort key ties
                .Select(u => new AdminUserDto
                {
                    Id = u.Id,
                    DisplayName = u.Username,
                    Email = u.Email,
                    IsGuest = u.IsGuest,
                    Role = u.Role,
                    EmailConfirmed = u.EmailConfirmed,
                    LockoutEndUtc = u.LockoutEndUtc,
                    CreatedAt = u.CreatedAt,
                    LastSeenAtUtc = u.LastSeenAtUtc
                })
                .ToPagedResultAsync(query);
        }

        public async Task<List<Guid>> GetStaleGuestIdsAsync(DateTime cutoffUtc)
        {
            return await _context.Users
                .AsNoTracking()
                .Where(u => u.IsGuest)
                .Where(u => (u.LastSeenAtUtc ?? u.CreatedAt) < cutoffUtc)
                .Select(u => u.Id)
                .ToListAsync();
        }

        public async Task<int> DeleteGuestsAsync(IReadOnlyCollection<Guid> userIds)
        {
            if (userIds.Count == 0)
                return 0;

            await using var transaction = await _context.Database.BeginTransactionAsync();

            await _context.FocusRecords.Where(f => userIds.Contains(f.UserId)).ExecuteDeleteAsync();
            await _context.RefreshTokens.Where(t => userIds.Contains(t.UserId)).ExecuteDeleteAsync();
            await _context.UserTokens.Where(t => userIds.Contains(t.UserId)).ExecuteDeleteAsync();
            var deleted = await _context.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();

            await transaction.CommitAsync();
            return deleted;
        }
    }
}

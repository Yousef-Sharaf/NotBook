using Microsoft.Extensions.Logging;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.Exceptions;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Domain.Entities;

namespace NotBook.Application.Services
{
    public class AdminService : IAdminService
    {
        private static readonly SortSpec DefaultSort = new("createdAt", Descending: true);

        private readonly IUserRepository _users;
        private readonly IAuthService _auth;
        private readonly TimeProvider _clock;
        private readonly ILogger<AdminService> _logger;

        public AdminService(IUserRepository users, IAuthService auth, TimeProvider clock, ILogger<AdminService> logger)
        {
            _users = users;
            _auth = auth;
            _clock = clock;
            _logger = logger;
        }

        public Task<PagedResult<AdminUserDto>> ListUsersAsync(UserListQuery query)
        {
            if (query.Role != null && !UserRoles.All.Contains(query.Role))
                throw new BusinessRuleException($"Unknown role '{query.Role}'.", "invalid_role");

            var sort = SortSpec.Parse(query.Sort, UserListQuery.SortFields, DefaultSort);
            return _users.SearchAsync(query, sort, _clock.GetUtcNow().UtcDateTime);
        }

        public async Task UnlockAsync(Guid userId)
        {
            var user = await _users.GetByIdAsync(userId) ?? throw new NotFoundException("User not found.");
            user.LockoutEndUtc = null;
            user.AccessFailedCount = 0;
            await _users.SaveChangesAsync();
            _logger.LogInformation("Admin unlocked account {UserId}", userId);
        }

        public async Task SetRoleAsync(Guid actingAdminId, Guid userId, string role)
        {
            if (!UserRoles.All.Contains(role))
                throw new BusinessRuleException($"Unknown role '{role}'.", "invalid_role");
            if (actingAdminId == userId)
                throw new BusinessRuleException("You can't change your own role.", "self_role_change");

            var user = await _users.GetByIdAsync(userId) ?? throw new NotFoundException("User not found.");
            if (user.IsGuest)
                throw new BusinessRuleException("Guests can't be given a role.", "guest_role");

            user.Role = role;
            await _users.SaveChangesAsync();
            // Role lives in the access token; force existing tokens to be re-issued.
            await _auth.LogoutEverywhereAsync(userId);
            _logger.LogInformation("Admin {AdminId} set role of {UserId} to {Role}", actingAdminId, userId, role);
        }

        public Task RevokeSessionsAsync(Guid userId) => _auth.LogoutEverywhereAsync(userId);
    }
}

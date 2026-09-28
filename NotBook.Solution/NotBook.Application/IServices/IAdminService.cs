using NotBook.Application.Common;
using NotBook.Application.DTOs;

namespace NotBook.Application.IServices
{
    public interface IAdminService
    {
        Task<PagedResult<AdminUserDto>> ListUsersAsync(UserListQuery query);
        Task UnlockAsync(Guid userId);
        Task SetRoleAsync(Guid actingAdminId, Guid userId, string role);
        Task RevokeSessionsAsync(Guid userId);
    }
}

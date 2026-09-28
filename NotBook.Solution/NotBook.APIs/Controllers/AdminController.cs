using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NotBook.APIs.Auth;
using NotBook.Application.Auth;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IServices;

namespace NotBook.APIs.Controllers
{
    [Route("api/admin")]
    [ApiController]
    [Produces("application/json")]
    [Authorize(Policy = NotBookPolicies.Admin)]
    public class AdminController : ControllerBase
    {
        private readonly IAdminService _adminService;

        public AdminController(IAdminService adminService)
        {
            _adminService = adminService;
        }

        /// <summary>Users. Search name/email; filter isGuest, role, locked; sort createdAt|displayName|lastSeen.</summary>
        [HttpGet("users")]
        public async Task<ActionResult<PagedResult<AdminUserDto>>> ListUsers([FromQuery] UserListQuery query) =>
            await _adminService.ListUsersAsync(query);

        [HttpPost("users/{id:guid}/unlock")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> Unlock(Guid id)
        {
            await _adminService.UnlockAsync(id);
            return NoContent();
        }

        [HttpPut("users/{id:guid}/role")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> SetRole(Guid id, SetRoleDto dto)
        {
            await _adminService.SetRoleAsync(User.GetUserId(), id, dto.Role);
            return NoContent();
        }

        /// <summary>Sign a user out of every device.</summary>
        [HttpPost("users/{id:guid}/revoke-sessions")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> RevokeSessions(Guid id)
        {
            await _adminService.RevokeSessionsAsync(id);
            return NoContent();
        }
    }
}

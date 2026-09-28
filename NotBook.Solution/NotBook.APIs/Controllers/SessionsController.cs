using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NotBook.APIs.Auth;
using NotBook.APIs.Setup;
using NotBook.Application.Auth;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IServices;
using NotBook.Application.Sessions;

namespace NotBook.APIs.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Produces("application/json")]
    public class SessionsController : ControllerBase
    {
        private readonly ISessionService _sessionService;
        private readonly ILiveSessionRegistry _registry;

        public SessionsController(ISessionService sessionService, ILiveSessionRegistry registry)
        {
            _sessionService = sessionService;
            _registry = registry;
        }

        /// <summary>Create a session. Requires a non-guest account with a confirmed email.</summary>
        [HttpPost]
        [Authorize(Policy = NotBookPolicies.VerifiedAccount)]
        public async Task<ActionResult<SessionResultDto>> CreateSession(CreateSessionDto dto) =>
            await _sessionService.CreateSessionAsync(dto, User.GetUserId());

        /// <summary>Sessions I created. Filter by status, search name/code, sort by createdAt|name|workDuration.</summary>
        [HttpGet("mine")]
        [Authorize(Policy = NotBookPolicies.Account)]
        public async Task<ActionResult<PagedResult<SessionListItemDto>>> ListMine([FromQuery] SessionListQuery query) =>
            await _sessionService.ListMineAsync(User.GetUserId(), query);

        /// <summary>Check a join code resolves to an active session (does not join it).</summary>
        [HttpPost("join")]
        [AllowAnonymous]
        // Code guessing is exactly what a limit should slow down.
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        public async Task<ActionResult<SessionResultDto>> JoinSession(JoinSessionDto dto) =>
            await _sessionService.JoinSessionAsync(dto);

        /// <summary>The live session I'm in (e.g. mid-grace after a refresh), or 204.</summary>
        [HttpGet("current")]
        [Authorize]
        [ProducesResponseType<CurrentSessionDto>(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public IActionResult GetCurrentSession()
        {
            var current = _registry.GetCurrentSession(User.GetUserId());
            return current == null
                ? NoContent()
                : Ok(new CurrentSessionDto(current.Value.SessionId, current.Value.JoinCode));
        }
    }

    public record CurrentSessionDto(Guid SessionId, string JoinCode);
}

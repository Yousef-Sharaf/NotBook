using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NotBook.APIs.Auth;
using NotBook.Application.Auth;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IServices;

namespace NotBook.APIs.Controllers
{
    [Route("api/stats")]
    [ApiController]
    [Produces("application/json")]
    // Guests get a clean 403 rather than an empty-looking stats screen: their history
    // is recorded but only visible once they have an account.
    [Authorize(Policy = NotBookPolicies.Account)]
    public class StatsController : ControllerBase
    {
        private readonly IStatsService _statsService;

        public StatsController(IStatsService statsService)
        {
            _statsService = statsService;
        }

        [HttpGet("me")]
        public async Task<ActionResult<StatsDto>> GetMyStats() =>
            await _statsService.GetMyStatsAsync(User.GetUserId());

        /// <summary>My completed Work phases. Filter by date range, search session name, sort by completedAt|workMinutes.</summary>
        [HttpGet("me/history")]
        public async Task<ActionResult<PagedResult<FocusRecordDto>>> GetMyHistory([FromQuery] FocusHistoryQuery query) =>
            await _statsService.GetHistoryAsync(User.GetUserId(), query);
    }
}

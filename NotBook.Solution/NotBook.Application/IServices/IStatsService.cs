using NotBook.Application.Common;
using NotBook.Application.DTOs;

namespace NotBook.Application.IServices
{
    public interface IStatsService
    {
        Task<StatsDto> GetMyStatsAsync(Guid userId);
        Task<PagedResult<FocusRecordDto>> GetHistoryAsync(Guid userId, FocusHistoryQuery query);
    }
}

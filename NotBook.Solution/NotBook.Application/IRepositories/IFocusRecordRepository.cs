using NotBook.Application.Common;
using NotBook.Application.DTOs;

namespace NotBook.Application.IRepositories
{
    public interface IFocusRecordRepository
    {
        Task<(int CompletedWorkPhases, int TotalFocusMinutes)> GetTotalsAsync(Guid userId);
        Task<PagedResult<FocusRecordDto>> GetHistoryAsync(Guid userId, FocusHistoryQuery query, SortSpec sort);
    }
}

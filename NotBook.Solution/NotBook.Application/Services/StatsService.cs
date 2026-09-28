using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.Exceptions;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;

namespace NotBook.Application.Services
{
    public class StatsService : IStatsService
    {
        private readonly IFocusRecordRepository _focusRecordRepository;

        public StatsService(IFocusRecordRepository focusRecordRepository)
        {
            _focusRecordRepository = focusRecordRepository;
        }

        public async Task<StatsDto> GetMyStatsAsync(Guid userId)
        {
            var (count, minutes) = await _focusRecordRepository.GetTotalsAsync(userId);
            return new StatsDto { CompletedWorkPhases = count, TotalFocusMinutes = minutes };
        }

        public Task<PagedResult<FocusRecordDto>> GetHistoryAsync(Guid userId, FocusHistoryQuery query)
        {
            if (query.FromUtc is { } from && query.ToUtc is { } to && from > to)
                throw new BusinessRuleException("'fromUtc' must be before 'toUtc'.", "invalid_range");

            var sort = SortSpec.Parse(query.Sort, FocusHistoryQuery.SortFields, new SortSpec("completedAt", Descending: true));
            return _focusRecordRepository.GetHistoryAsync(userId, query, sort);
        }
    }
}

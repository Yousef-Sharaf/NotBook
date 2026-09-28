using Microsoft.EntityFrameworkCore;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IRepositories;
using NotBook.Infrastructure.Data;

namespace NotBook.Infrastructure.Repository
{
    public class FocusRecordRepository : IFocusRecordRepository
    {
        private readonly AppDbContext _context;

        public FocusRecordRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<(int CompletedWorkPhases, int TotalFocusMinutes)> GetTotalsAsync(Guid userId)
        {
            // One aggregate round trip (was separate COUNT and SUM queries).
            var totals = await _context.FocusRecords
                .AsNoTracking()
                .Where(r => r.UserId == userId)
                .GroupBy(_ => 1)
                .Select(g => new { Count = g.Count(), Minutes = g.Sum(r => r.WorkMinutes) })
                .FirstOrDefaultAsync();

            return totals == null ? (0, 0) : (totals.Count, totals.Minutes);
        }

        public Task<PagedResult<FocusRecordDto>> GetHistoryAsync(Guid userId, FocusHistoryQuery query, SortSpec sort)
        {
            // The session name comes from a join inside the same projection — one query,
            // not one extra lookup per row.
            var records =
                from r in _context.FocusRecords.AsNoTracking()
                join s in _context.Sessions.AsNoTracking() on r.SessionId equals s.Id
                where r.UserId == userId
                select new { Record = r, SessionName = s.Name };

            if (query.FromUtc is { } from)
                records = records.Where(x => x.Record.CompletedAtUtc >= from);
            if (query.ToUtc is { } to)
                records = records.Where(x => x.Record.CompletedAtUtc <= to);

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var pattern = QueryExtensions.ContainsPattern(query.Search);
                records = records.Where(x => x.SessionName != null && EF.Functions.Like(x.SessionName, pattern, QueryExtensions.LikeEscape));
            }

            var ordered = sort.Field == "workMinutes"
                ? records.OrderByDirection(x => x.Record.WorkMinutes, sort.Descending)
                : records.OrderByDirection(x => x.Record.CompletedAtUtc, sort.Descending);

            return ordered
                .ThenBy(x => x.Record.Id)
                .Select(x => new FocusRecordDto
                {
                    Id = x.Record.Id,
                    SessionId = x.Record.SessionId,
                    SessionName = x.SessionName,
                    WorkMinutes = x.Record.WorkMinutes,
                    CompletedAtUtc = x.Record.CompletedAtUtc
                })
                .ToPagedResultAsync(query);
        }
    }
}

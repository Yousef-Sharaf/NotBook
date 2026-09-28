using Microsoft.EntityFrameworkCore;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.IRepositories;
using NotBook.Domain.Entities;
using NotBook.Infrastructure.Data;

namespace NotBook.Infrastructure.Repository
{
    public class SessionRepository : ISessionRepository
    {
        private readonly AppDbContext _context;

        public SessionRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<Session?> GetByIdAsync(Guid id)
        {
            return await _context.Sessions.FindAsync(id);
        }

        public async Task<Session?> GetByJoinCodeAsync(string joinCode)
        {
            return await _context.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.JoinCode == joinCode);
        }

        public async Task<Session?> GetActiveByJoinCodeAsync(string joinCode)
        {
            return await _context.Sessions.AsNoTracking()
                .FirstOrDefaultAsync(s => s.JoinCode == joinCode && s.EndedAtUtc == null);
        }

        public Task<PagedResult<SessionListItemDto>> ListByCreatorAsync(Guid userId, SessionListQuery query, SortSpec sort)
        {
            var sessions = _context.Sessions.AsNoTracking().Where(s => s.CreatedByUserId == userId);

            sessions = query.Status switch
            {
                SessionStatusFilter.Active => sessions.Where(s => s.EndedAtUtc == null),
                SessionStatusFilter.Ended => sessions.Where(s => s.EndedAtUtc != null),
                _ => sessions
            };

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var pattern = QueryExtensions.ContainsPattern(query.Search);
                sessions = sessions.Where(s =>
                    (s.Name != null && EF.Functions.Like(s.Name, pattern, QueryExtensions.LikeEscape)) ||
                    EF.Functions.Like(s.JoinCode, pattern, QueryExtensions.LikeEscape));
            }

            var ordered = sort.Field switch
            {
                "name" => sessions.OrderByDirection(s => s.Name, sort.Descending),
                "workDuration" => sessions.OrderByDirection(s => s.WorkDuration, sort.Descending),
                _ => sessions.OrderByDirection(s => s.CreatedAt, sort.Descending)
            };

            return ordered
                .ThenBy(s => s.Id)
                .Select(s => new SessionListItemDto
                {
                    Id = s.Id,
                    JoinCode = s.JoinCode,
                    Name = s.Name,
                    WorkDuration = s.WorkDuration,
                    BreakDuration = s.BreakDuration,
                    CreatedAt = s.CreatedAt,
                    EndedAtUtc = s.EndedAtUtc
                })
                .ToPagedResultAsync(query);
        }

        public async Task AddAsync(Session session)
        {
            await _context.Sessions.AddAsync(session);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }
    }
}

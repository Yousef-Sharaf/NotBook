using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Domain.Entities;

namespace NotBook.Application.IRepositories
{
    public interface ISessionRepository
    {
        Task<Session?> GetByIdAsync(Guid id);

        // Includes ended sessions — used only for the create-time join-code
        // uniqueness check, since the DB's unique index covers ended sessions too.
        Task<Session?> GetByJoinCodeAsync(string joinCode);

        // Excludes ended sessions — a dead join code should 404, not resolve.
        Task<Session?> GetActiveByJoinCodeAsync(string joinCode);

        Task<PagedResult<SessionListItemDto>> ListByCreatorAsync(Guid userId, SessionListQuery query, SortSpec sort);

        Task AddAsync(Session session);
        Task SaveChangesAsync();
    }
}

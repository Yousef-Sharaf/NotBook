using NotBook.Application.Common;
using NotBook.Application.DTOs;

namespace NotBook.Application.IServices
{
    public interface ISessionService
    {
        Task<SessionResultDto> CreateSessionAsync(CreateSessionDto dto, Guid createdByUserId);
        Task<SessionResultDto?> GetSessionByJoinCodeAsync(string joinCode);
        Task<SessionResultDto> JoinSessionAsync(JoinSessionDto dto);
        Task<PagedResult<SessionListItemDto>> ListMineAsync(Guid userId, SessionListQuery query);
    }
}

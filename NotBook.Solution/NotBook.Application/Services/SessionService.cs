using System.Security.Cryptography;
using NotBook.Application.Common;
using NotBook.Application.DTOs;
using NotBook.Application.Exceptions;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Domain.Entities;
using NotBook.Domain.Sessions;

namespace NotBook.Application.Services
{
    public class SessionService : ISessionService
    {
        private readonly ISessionRepository _sessionRepository;
        private readonly IUserRepository _userRepository;

        public SessionService(ISessionRepository sessionRepository, IUserRepository userRepository)
        {
            _sessionRepository = sessionRepository;
            _userRepository = userRepository;
        }

        public async Task<SessionResultDto> CreateSessionAsync(CreateSessionDto dto, Guid createdByUserId)
        {
            // Defense in depth: the [Authorize(Policy = "Account")] on the controller
            // already keeps guests out, and a userId from a valid JWT should always
            // resolve to a real user. This still guards against a stale/deleted-user
            // token instead of letting the FK insert fail with a raw 500 (Phase 1 risk).
            var user = await _userRepository.GetByIdAsync(createdByUserId)
                ?? throw new AuthenticationFailedException("Account no longer exists.");

            if (user.IsGuest)
                throw new ForbiddenException("Guests cannot create sessions.", "guest_forbidden");

            if (!user.EmailConfirmed)
                throw new ForbiddenException("Confirm your email address before creating sessions.", "email_unconfirmed");

            if (!SessionDurations.TryCreate(dto.WorkDuration, dto.BreakDuration, out _, out var durationsError))
                throw new BusinessRuleException(durationsError!, "invalid_durations");

            string joinCode;
            Session? existing;

            do
            {
                joinCode = GenerateJoinCode();
                existing = await _sessionRepository.GetByJoinCodeAsync(joinCode);
            }
            while (existing != null);

            var session = new Session
            {
                JoinCode = joinCode,
                Name = string.IsNullOrWhiteSpace(dto.Name) ? null : dto.Name.Trim(),
                WorkDuration = dto.WorkDuration,
                BreakDuration = dto.BreakDuration,
                CreatedByUserId = createdByUserId,
                UpdatedByUserId = createdByUserId
            };

            await _sessionRepository.AddAsync(session);
            await _sessionRepository.SaveChangesAsync();

            return ToDto(session);
        }

        private static string GenerateJoinCode()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var buffer = new byte[6];
            RandomNumberGenerator.Fill(buffer);
            return new string(buffer.Select(b => chars[b % chars.Length]).ToArray());
        }

        // SQLite compares strings case-sensitively; SQL Server's default collation doesn't.
        // Normalizing here keeps join-code lookups behaving the same on both.
        private static string NormalizeJoinCode(string joinCode) => joinCode.Trim().ToUpperInvariant();

        public async Task<SessionResultDto> JoinSessionAsync(JoinSessionDto dto)
        {
            var result = await GetSessionByJoinCodeAsync(dto.JoinCode);

            if (result == null)
            {
                throw new NotFoundException("The code is invalid.");
            }

            return result;
        }

        public async Task<SessionResultDto?> GetSessionByJoinCodeAsync(string joinCode)
        {
            var session = await _sessionRepository.GetActiveByJoinCodeAsync(NormalizeJoinCode(joinCode));

            return session == null ? null : ToDto(session);
        }

        public Task<PagedResult<SessionListItemDto>> ListMineAsync(Guid userId, SessionListQuery query)
        {
            var sort = SortSpec.Parse(query.Sort, SessionListQuery.SortFields, new SortSpec("createdAt", Descending: true));
            return _sessionRepository.ListByCreatorAsync(userId, query, sort);
        }

        private static SessionResultDto ToDto(Session session) => new()
        {
            Id = session.Id,
            JoinCode = session.JoinCode,
            Name = session.Name,
            WorkDuration = session.WorkDuration,
            BreakDuration = session.BreakDuration
        };
    }
}

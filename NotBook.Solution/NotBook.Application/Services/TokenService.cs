using Microsoft.Extensions.Logging;
using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Domain.Entities;

namespace NotBook.Application.Services
{
    public class TokenService : ITokenService
    {
        private readonly IRefreshTokenRepository _refreshTokens;
        private readonly IJwtTokenGenerator _jwt;
        private readonly TimeProvider _clock;
        private readonly ILogger<TokenService> _logger;

        public TokenService(
            IRefreshTokenRepository refreshTokens,
            IJwtTokenGenerator jwt,
            TimeProvider clock,
            ILogger<TokenService> logger)
        {
            _refreshTokens = refreshTokens;
            _jwt = jwt;
            _clock = clock;
            _logger = logger;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        public async Task<AuthSession> IssueAsync(User user, ClientInfo client)
        {
            var (raw, token) = NewToken(user.Id, Guid.NewGuid(), client);
            await _refreshTokens.AddAsync(token);
            await _refreshTokens.SaveChangesAsync();
            return BuildSession(user, raw, token);
        }

        public async Task<AuthSession> RefreshAsync(string rawRefreshToken, ClientInfo client)
        {
            var existing = await _refreshTokens.GetByHashAsync(SecureToken.Hash(rawRefreshToken))
                ?? throw new AuthenticationFailedException("Your session has expired. Please sign in again.", "refresh_invalid");

            var now = Now;

            if (existing.RevokedAtUtc is { } revokedAt)
            {
                var rotatedJustNow = existing.ReplacedByTokenId != null
                    && now - revokedAt <= AuthPolicy.RotationGracePeriod;

                if (existing.ReplacedByTokenId != null && !rotatedJustNow)
                {
                    // A token that was already exchanged is being replayed long after the
                    // fact: someone other than its owner has a copy. Kill the whole chain.
                    var revoked = await _refreshTokens.RevokeFamilyAsync(existing.FamilyId, "Reuse detected", now);
                    _logger.LogWarning(
                        "Refresh token reuse detected for user {UserId}; revoked {Count} tokens in family {FamilyId}",
                        existing.UserId, revoked, existing.FamilyId);
                }

                throw new AuthenticationFailedException(
                    "Your session has expired. Please sign in again.",
                    rotatedJustNow ? "refresh_rotated" : "refresh_revoked");
            }

            if (existing.ExpiresAtUtc <= now)
                throw new AuthenticationFailedException("Your session has expired. Please sign in again.", "refresh_expired");

            var user = existing.User;
            if (user.IsLockedOut(now))
                throw new AuthenticationFailedException("This account is temporarily locked.", "locked_out");

            var (raw, replacement) = NewToken(user.Id, existing.FamilyId, client);
            existing.RevokedAtUtc = now;
            existing.RevokedReason = "Rotated";
            existing.ReplacedByTokenId = replacement.Id;
            user.LastSeenAtUtc = now;

            await _refreshTokens.AddAsync(replacement);
            await _refreshTokens.SaveChangesAsync();

            return BuildSession(user, raw, replacement);
        }

        public async Task RevokeAsync(string rawRefreshToken)
        {
            var existing = await _refreshTokens.GetByHashAsync(SecureToken.Hash(rawRefreshToken));
            if (existing == null || existing.RevokedAtUtc != null)
                return;

            existing.RevokedAtUtc = Now;
            existing.RevokedReason = "Logout";
            await _refreshTokens.SaveChangesAsync();
        }

        public async Task RevokeAllForUserAsync(Guid userId, string reason)
        {
            var count = await _refreshTokens.RevokeAllForUserAsync(userId, reason, Now);
            _logger.LogInformation("Revoked {Count} refresh tokens for user {UserId} ({Reason})", count, userId, reason);
        }

        private (string Raw, RefreshToken Token) NewToken(Guid userId, Guid familyId, ClientInfo client)
        {
            var (raw, hash) = SecureToken.Create();
            var token = new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                TokenHash = hash,
                FamilyId = familyId,
                ExpiresAtUtc = Now + AuthPolicy.RefreshTokenLifetime,
                CreatedByIp = Truncate(client.IpAddress, 64),
                UserAgent = Truncate(client.UserAgent, 256)
            };
            return (raw, token);
        }

        private AuthSession BuildSession(User user, string rawRefreshToken, RefreshToken token)
        {
            var access = _jwt.Generate(user);
            var result = new AuthResultDto
            {
                Token = access.Token,
                ExpiresAtUtc = access.ExpiresAtUtc,
                User = UserMapper.ToDto(user)
            };
            return new AuthSession(result, rawRefreshToken, token.ExpiresAtUtc);
        }

        private static string? Truncate(string? value, int max) =>
            value == null ? null : value.Length <= max ? value : value[..max];
    }
}

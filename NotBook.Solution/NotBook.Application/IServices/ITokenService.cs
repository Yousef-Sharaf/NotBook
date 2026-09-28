using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Domain.Entities;

namespace NotBook.Application.IServices
{
    public interface ITokenService
    {
        // New access token + a refresh token starting a new family (a new device/login).
        Task<AuthSession> IssueAsync(User user, ClientInfo client);

        // Rotates the presented refresh token. Throws AuthenticationFailedException if it
        // is unknown, expired, or revoked; a revoked-by-rotation token presented outside
        // the grace window revokes its whole family (replay of a stolen token).
        Task<AuthSession> RefreshAsync(string rawRefreshToken, ClientInfo client);

        // Single-device logout. Unknown/already-revoked tokens are a silent no-op.
        Task RevokeAsync(string rawRefreshToken);

        Task RevokeAllForUserAsync(Guid userId, string reason);
    }
}

using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;

namespace NotBook.Application.IServices
{
    // currentUserId/currentIsGuest describe the caller's existing access token, if any
    // (null/false when anonymous). A guest calling Register or Google login is upgraded
    // in place, keeping their userId and history.
    public interface IAuthService
    {
        Task<AuthSession> RegisterAsync(RegisterDto dto, Guid? currentUserId, bool currentIsGuest, ClientInfo client);
        Task<AuthSession> LoginAsync(LoginDto dto, ClientInfo client);
        Task<AuthSession> GuestLoginAsync(GuestLoginDto dto, ClientInfo client);
        Task<AuthSession> GoogleLoginAsync(GoogleLoginDto dto, Guid? currentUserId, bool currentIsGuest, ClientInfo client, CancellationToken ct);
        Task<AuthSession> DevLoginAsync(DevLoginDto dto, ClientInfo client);

        Task<UserDto> GetMeAsync(Guid userId);

        // Revokes every refresh token and rotates the security stamp, so access tokens
        // already handed out stop working too.
        Task LogoutEverywhereAsync(Guid userId);

        // Used by JWT validation on every request (behind a short cache).
        Task<string?> GetSecurityStampAsync(Guid userId);
    }
}

namespace NotBook.Application.DTOs.Auth
{
    // What the client sees in a login/refresh response body. The refresh token is
    // deliberately NOT here — it travels only in an HttpOnly cookie (see AuthSession).
    public class AuthResultDto
    {
        public string Token { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public UserDto User { get; set; } = null!;
    }

    // Internal result of any successful sign-in: the public body plus the raw refresh
    // token the controller writes into the cookie.
    public record AuthSession(AuthResultDto Result, string RefreshToken, DateTime RefreshExpiresAtUtc);
}

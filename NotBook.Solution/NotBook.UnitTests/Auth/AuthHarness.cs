using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NotBook.Application.Auth;
using NotBook.Application.Services;
using NotBook.UnitTests.Fakes;

namespace NotBook.UnitTests.Auth
{
    // The real AuthService / TokenService / AccountService wired together over in-memory
    // fakes, so the tests exercise the actual interplay (lockout, rotation, reset
    // revoking sessions...) rather than mocked calls.
    public class AuthHarness
    {
        public FakeUserRepository Users { get; } = new();
        public FakeRefreshTokenRepository RefreshTokens { get; }
        public FakeUserTokenRepository UserTokens { get; } = new();
        public FakeEmailQueue Emails { get; } = new();
        public FakeAppLinkBuilder Links { get; } = new();
        public FakeStampInvalidator Stamps { get; } = new();
        public FakeGoogleTokenValidator Google { get; } = new();
        public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
        public FakePasswordService Passwords { get; } = new();

        public TokenService Tokens { get; }
        public AccountService Account { get; }
        public AuthService Auth { get; }

        public static readonly ClientInfo Client = new("127.0.0.1", "unit-test");

        public AuthHarness()
        {
            RefreshTokens = new FakeRefreshTokenRepository(Users);
            Tokens = new TokenService(RefreshTokens, new FakeJwtTokenGenerator(), Clock, NullLogger<TokenService>.Instance);
            Account = new AccountService(
                Users, UserTokens, Tokens, Passwords, Emails, Links, Stamps, Clock, NullLogger<AccountService>.Instance);
            Auth = new AuthService(
                Users, Tokens, Account, Passwords, Google, Stamps, Clock, NullLogger<AuthService>.Instance);
        }
    }
}

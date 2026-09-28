using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.UnitTests.Auth
{
    public class TokenServiceTests
    {
        private static async Task<(AuthHarness H, AuthSession Session)> SignedInAsync()
        {
            var h = new AuthHarness();
            var session = await h.Auth.GuestLoginAsync(new GuestLoginDto { DisplayName = "Ann" }, AuthHarness.Client);
            return (h, session);
        }

        [Fact]
        public async Task Issue_StoresOnlyTheHash()
        {
            var (h, session) = await SignedInAsync();

            var stored = Assert.Single(h.RefreshTokens.Tokens);
            Assert.NotEqual(session.RefreshToken, stored.TokenHash);
            Assert.Equal(SecureToken.Hash(session.RefreshToken), stored.TokenHash);
        }

        [Fact]
        public async Task Refresh_RotatesToken_OldOneNoLongerWorks()
        {
            var (h, session) = await SignedInAsync();

            var rotated = await h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client);

            Assert.NotEqual(session.RefreshToken, rotated.RefreshToken);
            Assert.Equal(session.Result.User.Id, rotated.Result.User.Id);
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client));
        }

        [Fact]
        public async Task Refresh_ReuseWithinGraceWindow_RejectedButFamilySurvives()
        {
            // Two tabs racing: the second presents the just-rotated token.
            var (h, session) = await SignedInAsync();
            var rotated = await h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client);

            var ex = await Assert.ThrowsAsync<AuthenticationFailedException>(
                () => h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client));
            Assert.Equal("refresh_rotated", ex.Code);

            // The legitimate new token still works.
            await h.Tokens.RefreshAsync(rotated.RefreshToken, AuthHarness.Client);
        }

        [Fact]
        public async Task Refresh_ReuseAfterGraceWindow_RevokesWholeFamily()
        {
            // A stolen, already-rotated token replayed later: the attacker AND the
            // legitimate holder of the newest token are both cut off.
            var (h, session) = await SignedInAsync();
            var rotated = await h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client);

            h.Clock.Advance(AuthPolicy.RotationGracePeriod + TimeSpan.FromSeconds(1));

            var ex = await Assert.ThrowsAsync<AuthenticationFailedException>(
                () => h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client));
            Assert.Equal("refresh_revoked", ex.Code);

            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync(rotated.RefreshToken, AuthHarness.Client));
        }

        [Fact]
        public async Task Refresh_Expired_Rejected()
        {
            var (h, session) = await SignedInAsync();
            h.Clock.Advance(AuthPolicy.RefreshTokenLifetime + TimeSpan.FromMinutes(1));

            var ex = await Assert.ThrowsAsync<AuthenticationFailedException>(
                () => h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client));
            Assert.Equal("refresh_expired", ex.Code);
        }

        [Fact]
        public async Task Refresh_UnknownToken_Rejected()
        {
            var (h, _) = await SignedInAsync();
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync("not-a-real-token", AuthHarness.Client));
        }

        [Fact]
        public async Task Revoke_LogsOutThatDeviceOnly()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(new RegisterDto { Email = "a@b.com", Password = "Passw0rd!", DisplayName = "A" }, null, false, AuthHarness.Client);
            var phone = await h.Auth.LoginAsync(new LoginDto { Email = "a@b.com", Password = "Passw0rd!" }, AuthHarness.Client);
            var laptop = await h.Auth.LoginAsync(new LoginDto { Email = "a@b.com", Password = "Passw0rd!" }, AuthHarness.Client);

            await h.Tokens.RevokeAsync(phone.RefreshToken);

            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync(phone.RefreshToken, AuthHarness.Client));
            await h.Tokens.RefreshAsync(laptop.RefreshToken, AuthHarness.Client); // unaffected
        }
    }
}

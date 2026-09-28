using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.UnitTests.Auth
{
    public class AccountServiceTests
    {
        private static async Task<(AuthHarness H, AuthSession Session)> RegisteredAsync()
        {
            var h = new AuthHarness();
            var session = await h.Auth.RegisterAsync(
                new RegisterDto { Email = "ann@example.com", Password = "Passw0rd!", DisplayName = "Ann" },
                null, false, AuthHarness.Client);
            return (h, session);
        }

        // --- Email confirmation ---

        [Fact]
        public async Task ConfirmEmail_ValidLink_ConfirmsAndIsSingleUse()
        {
            var (h, session) = await RegisteredAsync();
            var dto = new ConfirmEmailDto { UserId = session.Result.User.Id, Token = h.Links.LastConfirmationToken! };

            await h.Account.ConfirmEmailAsync(dto);
            Assert.True((await h.Users.GetByIdAsync(session.Result.User.Id))!.EmailConfirmed);

            await Assert.ThrowsAsync<BusinessRuleException>(() => h.Account.ConfirmEmailAsync(dto));
        }

        [Fact]
        public async Task ConfirmEmail_ExpiredLink_Rejected()
        {
            var (h, session) = await RegisteredAsync();
            h.Clock.Advance(AuthPolicy.EmailConfirmationLifetime + TimeSpan.FromMinutes(1));

            await Assert.ThrowsAsync<BusinessRuleException>(() => h.Account.ConfirmEmailAsync(
                new ConfirmEmailDto { UserId = session.Result.User.Id, Token = h.Links.LastConfirmationToken! }));
        }

        [Fact]
        public async Task ResendConfirmation_InvalidatesThePreviousLink()
        {
            var (h, session) = await RegisteredAsync();
            var firstToken = h.Links.LastConfirmationToken!;

            await h.Account.ResendEmailConfirmationAsync(session.Result.User.Id);

            await Assert.ThrowsAsync<BusinessRuleException>(() => h.Account.ConfirmEmailAsync(
                new ConfirmEmailDto { UserId = session.Result.User.Id, Token = firstToken }));
            await h.Account.ConfirmEmailAsync(
                new ConfirmEmailDto { UserId = session.Result.User.Id, Token = h.Links.LastConfirmationToken! });
        }

        // --- Forgot / reset ---

        [Fact]
        public async Task ForgotPassword_UnknownEmail_SucceedsSilently_SendsNothing()
        {
            var (h, _) = await RegisteredAsync();
            h.Emails.Sent.Clear();

            await h.Account.ForgotPasswordAsync(new ForgotPasswordDto { Email = "nobody@example.com" });

            Assert.Empty(h.Emails.Sent);
        }

        [Fact]
        public async Task ResetPassword_ChangesPassword_SignsOutEverywhere_RotatesStamp()
        {
            var (h, session) = await RegisteredAsync();
            var userId = session.Result.User.Id;
            var stampBefore = (await h.Users.GetByIdAsync(userId))!.SecurityStamp;

            await h.Account.ForgotPasswordAsync(new ForgotPasswordDto { Email = "ANN@example.com" });
            await h.Account.ResetPasswordAsync(new ResetPasswordDto
            {
                Email = "ann@example.com",
                Token = h.Links.LastResetToken!,
                NewPassword = "N3wPassword"
            });

            // Old password out, new password in.
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.LoginAsync(
                new LoginDto { Email = "ann@example.com", Password = "Passw0rd!" }, AuthHarness.Client));
            await h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "N3wPassword" }, AuthHarness.Client);

            // Pre-reset session is dead; stamp rotated so old access tokens die too.
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync(session.RefreshToken, AuthHarness.Client));
            Assert.NotEqual(stampBefore, (await h.Users.GetByIdAsync(userId))!.SecurityStamp);
            Assert.Contains(userId, h.Stamps.Invalidated);
        }

        [Fact]
        public async Task ResetPassword_TokenIsSingleUse()
        {
            var (h, _) = await RegisteredAsync();
            await h.Account.ForgotPasswordAsync(new ForgotPasswordDto { Email = "ann@example.com" });
            var dto = new ResetPasswordDto { Email = "ann@example.com", Token = h.Links.LastResetToken!, NewPassword = "N3wPassword" };

            await h.Account.ResetPasswordAsync(dto);

            await Assert.ThrowsAsync<BusinessRuleException>(() => h.Account.ResetPasswordAsync(dto));
        }

        [Fact]
        public async Task ResetPassword_ExpiredToken_Rejected()
        {
            var (h, _) = await RegisteredAsync();
            await h.Account.ForgotPasswordAsync(new ForgotPasswordDto { Email = "ann@example.com" });
            h.Clock.Advance(AuthPolicy.PasswordResetLifetime + TimeSpan.FromMinutes(1));

            await Assert.ThrowsAsync<BusinessRuleException>(() => h.Account.ResetPasswordAsync(new ResetPasswordDto
            {
                Email = "ann@example.com", Token = h.Links.LastResetToken!, NewPassword = "N3wPassword"
            }));
        }

        [Fact]
        public async Task ResetPassword_ClearsLockout()
        {
            var (h, session) = await RegisteredAsync();
            for (var i = 0; i < AuthPolicy.MaxFailedAccessAttempts; i++)
                await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.LoginAsync(
                    new LoginDto { Email = "ann@example.com", Password = "Wrong123" }, AuthHarness.Client));

            await h.Account.ForgotPasswordAsync(new ForgotPasswordDto { Email = "ann@example.com" });
            await h.Account.ResetPasswordAsync(new ResetPasswordDto
            {
                Email = "ann@example.com", Token = h.Links.LastResetToken!, NewPassword = "N3wPassword"
            });

            await h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "N3wPassword" }, AuthHarness.Client);
        }

        // --- Change password ---

        [Fact]
        public async Task ChangePassword_WrongCurrent_Rejected()
        {
            var (h, session) = await RegisteredAsync();

            var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => h.Account.ChangePasswordAsync(
                session.Result.User.Id,
                new ChangePasswordDto { CurrentPassword = "Wrong123", NewPassword = "N3wPassword" },
                AuthHarness.Client));
            Assert.Equal("wrong_password", ex.Code);
        }

        [Fact]
        public async Task ChangePassword_SignsOutOtherDevices_KeepsThisOneViaNewSession()
        {
            var (h, otherDevice) = await RegisteredAsync();

            var fresh = await h.Account.ChangePasswordAsync(
                otherDevice.Result.User.Id,
                new ChangePasswordDto { CurrentPassword = "Passw0rd!", NewPassword = "N3wPassword" },
                AuthHarness.Client);

            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync(otherDevice.RefreshToken, AuthHarness.Client));
            await h.Tokens.RefreshAsync(fresh.RefreshToken, AuthHarness.Client);
        }
    }
}

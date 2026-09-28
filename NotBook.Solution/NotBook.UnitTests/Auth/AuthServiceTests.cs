using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.UnitTests.Auth
{
    public class AuthServiceTests
    {
        private static RegisterDto Register(string email = "ann@example.com", string password = "Passw0rd!", string name = "Ann") =>
            new() { Email = email, Password = password, DisplayName = name };

        // --- Registration ---

        [Fact]
        public async Task Register_CreatesUnconfirmedAccount_AndEmailsConfirmationLink()
        {
            var h = new AuthHarness();

            var session = await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);

            Assert.False(session.Result.User.IsGuest);
            Assert.False(session.Result.User.EmailConfirmed);
            Assert.NotEmpty(session.RefreshToken);
            Assert.Single(h.Emails.Sent, m => m.To == "ann@example.com");
            Assert.NotNull(h.Links.LastConfirmationToken);
        }

        [Fact]
        public async Task Register_StoresHashNotPlaintext()
        {
            var h = new AuthHarness();
            var session = await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);

            var user = await h.Users.GetByIdAsync(session.Result.User.Id);
            Assert.NotEqual("Passw0rd!", user!.PasswordHash);
        }

        [Fact]
        public async Task Register_DuplicateEmail_CaseInsensitive_ThrowsConflict()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(Register("ann@example.com"), null, false, AuthHarness.Client);

            var ex = await Assert.ThrowsAsync<ConflictException>(
                () => h.Auth.RegisterAsync(Register("ANN@Example.com"), null, false, AuthHarness.Client));
            Assert.Equal("email_taken", ex.Code);
        }

        [Fact]
        public async Task Register_WeakPassword_Rejected()
        {
            var h = new AuthHarness();
            await Assert.ThrowsAsync<BusinessRuleException>(
                () => h.Auth.RegisterAsync(Register(password: "short"), null, false, AuthHarness.Client));
        }

        [Fact]
        public async Task Register_AsGuest_UpgradesInPlace()
        {
            var h = new AuthHarness();
            var guest = await h.Auth.GuestLoginAsync(new GuestLoginDto { DisplayName = "Temp" }, AuthHarness.Client);

            var account = await h.Auth.RegisterAsync(Register(), guest.Result.User.Id, currentIsGuest: true, AuthHarness.Client);

            Assert.Equal(guest.Result.User.Id, account.Result.User.Id);
            Assert.False(account.Result.User.IsGuest);
        }

        // --- Login + lockout ---

        [Fact]
        public async Task Login_CorrectPassword_Succeeds()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);

            var session = await h.Auth.LoginAsync(new LoginDto { Email = "Ann@Example.com", Password = "Passw0rd!" }, AuthHarness.Client);

            Assert.Equal("Ann", session.Result.User.DisplayName);
        }

        [Fact]
        public async Task Login_UnknownEmail_AndWrongPassword_GiveTheSameError()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);

            var unknown = await Assert.ThrowsAsync<AuthenticationFailedException>(
                () => h.Auth.LoginAsync(new LoginDto { Email = "nobody@example.com", Password = "Passw0rd!" }, AuthHarness.Client));
            var wrong = await Assert.ThrowsAsync<AuthenticationFailedException>(
                () => h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "Wrong123" }, AuthHarness.Client));

            Assert.Equal(unknown.Message, wrong.Message); // no account enumeration
            Assert.Equal("invalid_credentials", wrong.Code);
        }

        [Fact]
        public async Task Login_FiveFailures_LocksAccount_EvenForTheCorrectPassword()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);
            var wrong = new LoginDto { Email = "ann@example.com", Password = "Wrong123" };

            for (var i = 0; i < AuthPolicy.MaxFailedAccessAttempts - 1; i++)
                await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.LoginAsync(wrong, AuthHarness.Client));

            var locking = await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.LoginAsync(wrong, AuthHarness.Client));
            Assert.Equal("locked_out", locking.Code);

            var right = new LoginDto { Email = "ann@example.com", Password = "Passw0rd!" };
            var stillLocked = await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.LoginAsync(right, AuthHarness.Client));
            Assert.Equal("locked_out", stillLocked.Code);
        }

        [Fact]
        public async Task Login_AfterLockoutExpires_Succeeds_AndResetsCounter()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);
            var wrong = new LoginDto { Email = "ann@example.com", Password = "Wrong123" };
            for (var i = 0; i < AuthPolicy.MaxFailedAccessAttempts; i++)
                await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.LoginAsync(wrong, AuthHarness.Client));

            h.Clock.Advance(AuthPolicy.LockoutDuration + TimeSpan.FromSeconds(1));

            var session = await h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "Passw0rd!" }, AuthHarness.Client);
            var user = await h.Users.GetByIdAsync(session.Result.User.Id);
            Assert.Equal(0, user!.AccessFailedCount);
            Assert.Null(user.LockoutEndUtc);
        }

        [Fact]
        public async Task Login_SuccessfulLogin_ResetsFailureCount()
        {
            var h = new AuthHarness();
            await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);
            await Assert.ThrowsAsync<AuthenticationFailedException>(
                () => h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "Wrong123" }, AuthHarness.Client));

            var session = await h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "Passw0rd!" }, AuthHarness.Client);

            Assert.Equal(0, (await h.Users.GetByIdAsync(session.Result.User.Id))!.AccessFailedCount);
        }

        // --- Guest / dev / Google ---

        [Fact]
        public async Task GuestLogin_TrimsName_AndBlankIsRejected()
        {
            var h = new AuthHarness();
            var result = await h.Auth.GuestLoginAsync(new GuestLoginDto { DisplayName = "  Ann  " }, AuthHarness.Client);
            Assert.Equal("Ann", result.Result.User.DisplayName);

            await Assert.ThrowsAsync<BusinessRuleException>(
                () => h.Auth.GuestLoginAsync(new GuestLoginDto { DisplayName = "   " }, AuthHarness.Client));
        }

        [Fact]
        public async Task DevLogin_SameNameTwice_ReturnsSameConfirmedAccount()
        {
            var h = new AuthHarness();
            var first = await h.Auth.DevLoginAsync(new DevLoginDto { DisplayName = "Repeat" }, AuthHarness.Client);
            var second = await h.Auth.DevLoginAsync(new DevLoginDto { DisplayName = "Repeat" }, AuthHarness.Client);

            Assert.Equal(first.Result.User.Id, second.Result.User.Id);
            Assert.True(second.Result.User.EmailConfirmed);
        }

        [Fact]
        public async Task GoogleLogin_ExistingIdentity_LogsIntoSameAccount()
        {
            var h = new AuthHarness();
            h.Google.Register("tok", new GoogleIdentity("sub-1", "a@example.com", "Ann", EmailVerified: true));

            var first = await h.Auth.GoogleLoginAsync(new GoogleLoginDto { IdToken = "tok" }, null, false, AuthHarness.Client, default);
            var second = await h.Auth.GoogleLoginAsync(new GoogleLoginDto { IdToken = "tok" }, null, false, AuthHarness.Client, default);

            Assert.Equal(first.Result.User.Id, second.Result.User.Id);
            Assert.True(second.Result.User.EmailConfirmed);
        }

        [Fact]
        public async Task GoogleLogin_FromGuest_UpgradesInPlace()
        {
            var h = new AuthHarness();
            var guest = await h.Auth.GuestLoginAsync(new GuestLoginDto { DisplayName = "Temp" }, AuthHarness.Client);
            h.Google.Register("tok", new GoogleIdentity("sub-1", "a@example.com", "Ann", EmailVerified: true));

            var upgraded = await h.Auth.GoogleLoginAsync(new GoogleLoginDto { IdToken = "tok" }, guest.Result.User.Id, true, AuthHarness.Client, default);

            Assert.Equal(guest.Result.User.Id, upgraded.Result.User.Id);
            Assert.False(upgraded.Result.User.IsGuest);
        }

        [Fact]
        public async Task GoogleLogin_VerifiedEmailMatchingPasswordAccount_LinksInsteadOfDuplicating()
        {
            var h = new AuthHarness();
            var passwordAccount = await h.Auth.RegisterAsync(Register("ann@example.com"), null, false, AuthHarness.Client);
            h.Google.Register("tok", new GoogleIdentity("sub-1", "ANN@example.com", "Ann", EmailVerified: true));

            var google = await h.Auth.GoogleLoginAsync(new GoogleLoginDto { IdToken = "tok" }, null, false, AuthHarness.Client, default);

            Assert.Equal(passwordAccount.Result.User.Id, google.Result.User.Id);
            Assert.True(google.Result.User.HasGoogle);
            Assert.True(google.Result.User.EmailConfirmed);
        }

        // --- Me / logout everywhere ---

        [Fact]
        public async Task GetMe_MissingUser_ThrowsAuthenticationFailed()
        {
            var h = new AuthHarness();
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Auth.GetMeAsync(Guid.NewGuid()));
        }

        [Fact]
        public async Task LogoutEverywhere_RevokesAllRefreshTokens_RotatesStamp_InvalidatesCache()
        {
            var h = new AuthHarness();
            var s1 = await h.Auth.RegisterAsync(Register(), null, false, AuthHarness.Client);
            await h.Auth.LoginAsync(new LoginDto { Email = "ann@example.com", Password = "Passw0rd!" }, AuthHarness.Client);
            var userId = s1.Result.User.Id;
            var stampBefore = (await h.Users.GetByIdAsync(userId))!.SecurityStamp;

            await h.Auth.LogoutEverywhereAsync(userId);

            Assert.All(h.RefreshTokens.Tokens, t => Assert.NotNull(t.RevokedAtUtc));
            Assert.NotEqual(stampBefore, (await h.Users.GetByIdAsync(userId))!.SecurityStamp);
            Assert.Contains(userId, h.Stamps.Invalidated);
            await Assert.ThrowsAsync<AuthenticationFailedException>(() => h.Tokens.RefreshAsync(s1.RefreshToken, AuthHarness.Client));
        }
    }
}

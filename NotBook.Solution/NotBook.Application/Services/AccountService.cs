using Microsoft.Extensions.Logging;
using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Domain.Entities;

namespace NotBook.Application.Services
{
    public class AccountService : IAccountService
    {
        private readonly IUserRepository _users;
        private readonly IUserTokenRepository _userTokens;
        private readonly ITokenService _tokens;
        private readonly IPasswordService _passwords;
        private readonly IEmailQueue _emails;
        private readonly IAppLinkBuilder _links;
        private readonly ISecurityStampInvalidator _stampInvalidator;
        private readonly TimeProvider _clock;
        private readonly ILogger<AccountService> _logger;

        public AccountService(
            IUserRepository users,
            IUserTokenRepository userTokens,
            ITokenService tokens,
            IPasswordService passwords,
            IEmailQueue emails,
            IAppLinkBuilder links,
            ISecurityStampInvalidator stampInvalidator,
            TimeProvider clock,
            ILogger<AccountService> logger)
        {
            _users = users;
            _userTokens = userTokens;
            _tokens = tokens;
            _passwords = passwords;
            _emails = emails;
            _links = links;
            _stampInvalidator = stampInvalidator;
            _clock = clock;
            _logger = logger;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        public async Task SendEmailConfirmationAsync(User user)
        {
            if (user.Email == null || user.EmailConfirmed)
                return;

            var raw = await CreateTokenAsync(user.Id, UserTokenPurpose.EmailConfirmation, AuthPolicy.EmailConfirmationLifetime);
            _emails.Enqueue(EmailTemplates.ConfirmEmail(user.Email, user.Username, _links.EmailConfirmation(user.Id, raw)));
        }

        public async Task ResendEmailConfirmationAsync(Guid userId)
        {
            var user = await _users.GetByIdAsync(userId)
                ?? throw new AuthenticationFailedException("Account no longer exists.");

            if (user.IsGuest || user.Email == null)
                throw new BusinessRuleException("This account has no email address to confirm.", "no_email");
            if (user.EmailConfirmed)
                throw new BusinessRuleException("Your email is already confirmed.", "already_confirmed");

            await SendEmailConfirmationAsync(user);
        }

        public async Task ConfirmEmailAsync(ConfirmEmailDto dto)
        {
            var now = Now;
            var token = await _userTokens.GetUsableAsync(
                dto.UserId, UserTokenPurpose.EmailConfirmation, SecureToken.Hash(dto.Token), now);

            var user = token == null ? null : await _users.GetByIdAsync(dto.UserId);
            if (token == null || user == null)
                throw new BusinessRuleException("This confirmation link is invalid or has expired.", "invalid_link");

            token.ConsumedAtUtc = now;
            user.EmailConfirmed = true;
            await _users.SaveChangesAsync();
        }

        public async Task ForgotPasswordAsync(ForgotPasswordDto dto)
        {
            var user = await _users.GetByNormalizedEmailAsync(User.NormalizeEmail(dto.Email));

            // Same outcome for "no such account" as for success: the response must not
            // tell an attacker which emails are registered.
            if (user == null || user.IsGuest || user.Email == null)
            {
                _logger.LogInformation("Password reset requested for an unknown email");
                return;
            }

            var raw = await CreateTokenAsync(user.Id, UserTokenPurpose.PasswordReset, AuthPolicy.PasswordResetLifetime);
            _emails.Enqueue(EmailTemplates.ResetPassword(user.Email, user.Username, _links.PasswordReset(user.Email, raw)));
        }

        public async Task ResetPasswordAsync(ResetPasswordDto dto)
        {
            var now = Now;
            var user = await _users.GetByNormalizedEmailAsync(User.NormalizeEmail(dto.Email));
            var token = user == null
                ? null
                : await _userTokens.GetUsableAsync(user.Id, UserTokenPurpose.PasswordReset, SecureToken.Hash(dto.Token), now);

            if (user == null || token == null)
                throw new BusinessRuleException("This reset link is invalid or has expired.", "invalid_link");

            token.ConsumedAtUtc = now;
            user.PasswordHash = _passwords.Hash(dto.NewPassword);
            // Following the link proved control of the inbox.
            user.EmailConfirmed = true;
            user.AccessFailedCount = 0;
            user.LockoutEndUtc = null;
            RotateSecurityStamp(user);

            await _userTokens.InvalidateAllAsync(user.Id, UserTokenPurpose.PasswordReset, now);
            await _users.SaveChangesAsync();
            await _tokens.RevokeAllForUserAsync(user.Id, "Password reset");
            _stampInvalidator.Invalidate(user.Id);
        }

        public async Task<AuthSession> ChangePasswordAsync(Guid userId, ChangePasswordDto dto, ClientInfo client)
        {
            var user = await _users.GetByIdAsync(userId)
                ?? throw new AuthenticationFailedException("Account no longer exists.");

            if (user.PasswordHash == null)
                throw new BusinessRuleException(
                    "This account has no password yet. Use \"Forgot password\" to set one.", "no_password");

            if (_passwords.Verify(user.PasswordHash, dto.CurrentPassword) == PasswordCheck.Failed)
                throw new BusinessRuleException("Your current password is incorrect.", "wrong_password");

            user.PasswordHash = _passwords.Hash(dto.NewPassword);
            RotateSecurityStamp(user);
            await _users.SaveChangesAsync();

            await _tokens.RevokeAllForUserAsync(user.Id, "Password changed");
            _stampInvalidator.Invalidate(user.Id);

            return await _tokens.IssueAsync(user, client);
        }

        private async Task<string> CreateTokenAsync(Guid userId, UserTokenPurpose purpose, TimeSpan lifetime)
        {
            var now = Now;
            await _userTokens.InvalidateAllAsync(userId, purpose, now);

            var (raw, hash) = SecureToken.Create();
            await _userTokens.AddAsync(new UserToken
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Purpose = purpose,
                TokenHash = hash,
                ExpiresAtUtc = now + lifetime
            });
            await _userTokens.SaveChangesAsync();
            return raw;
        }

        internal static void RotateSecurityStamp(User user) => user.SecurityStamp = Guid.NewGuid().ToString("N");
    }
}

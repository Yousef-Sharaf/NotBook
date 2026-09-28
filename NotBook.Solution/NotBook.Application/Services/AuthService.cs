using Microsoft.Extensions.Logging;
using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;
using NotBook.Application.IRepositories;
using NotBook.Application.IServices;
using NotBook.Domain.Entities;

namespace NotBook.Application.Services
{
    public class AuthService : IAuthService
    {
        private static readonly TimeSpan LastSeenThrottle = TimeSpan.FromHours(1);

        // Hashed once per process. Verifying against it when an email is unknown makes a
        // "no such user" login take as long as a "wrong password" one (no timing oracle).
        private static string? _dummyHash;

        private readonly IUserRepository _userRepository;
        private readonly ITokenService _tokens;
        private readonly IAccountService _account;
        private readonly IPasswordService _passwords;
        private readonly IGoogleTokenValidator _googleValidator;
        private readonly ISecurityStampInvalidator _stampInvalidator;
        // The app clock (see AppClock in APIs/Setup), injected as a plain TimeProvider
        // so Application stays decoupled from the APIs-layer keyed-service constant.
        private readonly TimeProvider _clock;
        private readonly ILogger<AuthService> _logger;

        public AuthService(
            IUserRepository userRepository,
            ITokenService tokens,
            IAccountService account,
            IPasswordService passwords,
            IGoogleTokenValidator googleValidator,
            ISecurityStampInvalidator stampInvalidator,
            TimeProvider clock,
            ILogger<AuthService> logger)
        {
            _userRepository = userRepository;
            _tokens = tokens;
            _account = account;
            _passwords = passwords;
            _googleValidator = googleValidator;
            _stampInvalidator = stampInvalidator;
            _clock = clock;
            _logger = logger;
        }

        private DateTime Now => _clock.GetUtcNow().UtcDateTime;

        public async Task<AuthSession> RegisterAsync(
            RegisterDto dto, Guid? currentUserId, bool currentIsGuest, ClientInfo client)
        {
            var passwordError = PasswordPolicy.Validate(dto.Password);
            if (passwordError != null)
                throw new BusinessRuleException(passwordError, "weak_password");

            var email = dto.Email.Trim();
            var normalized = User.NormalizeEmail(email);
            if (await _userRepository.ExistsByNormalizedEmailAsync(normalized))
                throw new ConflictException("An account with this email already exists.", "email_taken");

            // A guest registering keeps their identity (and focus history).
            User? user = null;
            if (currentUserId is { } guestId && currentIsGuest)
            {
                user = await _userRepository.GetByIdAsync(guestId);
                if (user is { IsGuest: false })
                    user = null;
            }

            var isNew = user == null;
            user ??= new User();

            user.Username = dto.DisplayName.Trim();
            user.Email = email;
            user.NormalizedEmail = normalized;
            user.EmailConfirmed = false;
            user.PasswordHash = _passwords.Hash(dto.Password);
            user.IsGuest = false;
            user.LastSeenAtUtc = Now;

            if (isNew)
                await _userRepository.AddAsync(user);

            await _userRepository.SaveChangesAsync();
            _logger.LogInformation(isNew ? "Registered account {UserId}" : "Upgraded guest {UserId} to an account", user.Id);

            await _account.SendEmailConfirmationAsync(user);
            return await _tokens.IssueAsync(user, client);
        }

        public async Task<AuthSession> LoginAsync(LoginDto dto, ClientInfo client)
        {
            var now = Now;
            var user = await _userRepository.GetByNormalizedEmailAsync(User.NormalizeEmail(dto.Email));

            if (user?.PasswordHash == null)
            {
                _passwords.Verify(_dummyHash ??= _passwords.Hash("timing-equalizer-1"), dto.Password);
                throw new AuthenticationFailedException("Invalid email or password.", "invalid_credentials");
            }

            if (user.IsLockedOut(now))
                throw LockedOut(user, now);

            var check = _passwords.Verify(user.PasswordHash, dto.Password);
            if (check == PasswordCheck.Failed)
            {
                user.AccessFailedCount++;
                if (user.AccessFailedCount >= AuthPolicy.MaxFailedAccessAttempts)
                {
                    user.AccessFailedCount = 0;
                    user.LockoutEndUtc = now + AuthPolicy.LockoutDuration;
                    _logger.LogWarning("Account {UserId} locked out after repeated failed logins", user.Id);
                    await _userRepository.SaveChangesAsync();
                    throw LockedOut(user, now);
                }

                await _userRepository.SaveChangesAsync();
                throw new AuthenticationFailedException("Invalid email or password.", "invalid_credentials");
            }

            if (check == PasswordCheck.SuccessRehashNeeded)
                user.PasswordHash = _passwords.Hash(dto.Password);

            user.AccessFailedCount = 0;
            user.LockoutEndUtc = null;
            user.LastSeenAtUtc = now;
            await _userRepository.SaveChangesAsync();

            return await _tokens.IssueAsync(user, client);
        }

        public async Task<AuthSession> GuestLoginAsync(GuestLoginDto dto, ClientInfo client)
        {
            var name = dto.DisplayName.Trim();
            if (name.Length == 0)
                throw new BusinessRuleException("Display name is required.", "display_name_required");

            var user = new User
            {
                Username = name,
                IsGuest = true,
                LastSeenAtUtc = Now
            };

            await _userRepository.AddAsync(user);
            await _userRepository.SaveChangesAsync();

            return await _tokens.IssueAsync(user, client);
        }

        public async Task<AuthSession> GoogleLoginAsync(
            GoogleLoginDto dto, Guid? currentUserId, bool currentIsGuest, ClientInfo client, CancellationToken ct)
        {
            var identity = await _googleValidator.ValidateAsync(dto.IdToken, ct);
            var now = Now;

            // 1) An account already exists for this Google identity: log into it as-is.
            //    The current caller's guest row (if any) is left untouched — no merge.
            var existing = await _userRepository.GetByGoogleSubjectAsync(identity.Subject);

            // 2) Otherwise, a password account with the same *verified* email gets Google
            //    linked to it, rather than a duplicate account being created.
            if (existing == null && identity.EmailVerified && identity.Email != null)
            {
                existing = await _userRepository.GetByNormalizedEmailAsync(User.NormalizeEmail(identity.Email));
                if (existing != null)
                {
                    existing.GoogleSubject = identity.Subject;
                    existing.EmailConfirmed = true;
                    _logger.LogInformation("Linked Google sign-in to existing account {UserId}", existing.Id);
                }
            }

            if (existing != null)
            {
                if (existing.IsLockedOut(now))
                    throw LockedOut(existing, now);

                existing.LastSeenAtUtc = now;
                await _userRepository.SaveChangesAsync();
                return await _tokens.IssueAsync(existing, client);
            }

            // 3) The caller is a guest with no matching account yet: upgrade them in place,
            //    keeping the same userId so their session/focus history carries over.
            User? user = null;
            if (currentUserId is { } guestId && currentIsGuest)
            {
                user = await _userRepository.GetByIdAsync(guestId);
                if (user is { IsGuest: false })
                    user = null;
            }

            var isNew = user == null;
            user ??= new User
            {
                Username = identity.Name
                    ?? (identity.Email is { } e ? e.Split('@')[0] : null)
                    ?? "User"
            };

            user.GoogleSubject = identity.Subject;
            user.Email = identity.Email;
            user.NormalizedEmail = identity.Email == null ? null : User.NormalizeEmail(identity.Email);
            user.EmailConfirmed = identity.EmailVerified;
            user.IsGuest = false;
            user.LastSeenAtUtc = now;

            if (isNew)
                await _userRepository.AddAsync(user);

            await _userRepository.SaveChangesAsync();
            _logger.LogInformation(isNew ? "Google login: created account {UserId}" : "Google login: upgraded guest {UserId}", user.Id);
            return await _tokens.IssueAsync(user, client);
        }

        public async Task<AuthSession> DevLoginAsync(DevLoginDto dto, ClientInfo client)
        {
            var name = dto.DisplayName.Trim();
            if (name.Length == 0)
                throw new BusinessRuleException("Display name is required.", "display_name_required");

            // A fixed, unmistakable prefix that can never collide with a real numeric
            // Google `sub`. Logging in again with the same name returns the same account.
            var devKey = "dev|" + name.ToLowerInvariant();
            var user = await _userRepository.GetByGoogleSubjectAsync(devKey);

            if (user == null)
            {
                user = new User
                {
                    Username = name,
                    GoogleSubject = devKey,
                    IsGuest = false,
                    EmailConfirmed = true,
                    LastSeenAtUtc = Now
                };
                await _userRepository.AddAsync(user);
            }
            else
            {
                user.LastSeenAtUtc = Now;
            }

            await _userRepository.SaveChangesAsync();
            return await _tokens.IssueAsync(user, client);
        }

        public async Task<UserDto> GetMeAsync(Guid userId)
        {
            var user = await _userRepository.GetByIdAsync(userId)
                ?? throw new AuthenticationFailedException("Account no longer exists.", "account_missing");

            if (user.LastSeenAtUtc == null || Now - user.LastSeenAtUtc.Value > LastSeenThrottle)
            {
                user.LastSeenAtUtc = Now;
                await _userRepository.SaveChangesAsync();
            }

            return UserMapper.ToDto(user);
        }

        public async Task LogoutEverywhereAsync(Guid userId)
        {
            var user = await _userRepository.GetByIdAsync(userId)
                ?? throw new AuthenticationFailedException("Account no longer exists.", "account_missing");

            AccountService.RotateSecurityStamp(user);
            await _userRepository.SaveChangesAsync();
            await _tokens.RevokeAllForUserAsync(userId, "Logout everywhere");
            _stampInvalidator.Invalidate(userId);
        }

        public async Task<string?> GetSecurityStampAsync(Guid userId)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            return user?.SecurityStamp;
        }

        private static AuthenticationFailedException LockedOut(User user, DateTime now)
        {
            var minutes = Math.Max(1, (int)Math.Ceiling((user.LockoutEndUtc!.Value - now).TotalMinutes));
            return new AuthenticationFailedException(
                $"Too many failed attempts. This account is locked for {minutes} more minute(s).", "locked_out");
        }
    }
}

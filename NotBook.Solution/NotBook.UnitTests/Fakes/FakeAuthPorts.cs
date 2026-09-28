using NotBook.Application.Auth;
using NotBook.Application.IRepositories;
using NotBook.Domain.Entities;

namespace NotBook.UnitTests.Fakes
{
    public class FakeRefreshTokenRepository : IRefreshTokenRepository
    {
        private readonly FakeUserRepository _users;

        public FakeRefreshTokenRepository(FakeUserRepository users)
        {
            _users = users;
        }

        public List<RefreshToken> Tokens { get; } = new();

        public async Task<RefreshToken?> GetByHashAsync(string tokenHash)
        {
            var token = Tokens.FirstOrDefault(t => t.TokenHash == tokenHash);
            if (token != null)
                token.User = (await _users.GetByIdAsync(token.UserId))!;
            return token;
        }

        public Task AddAsync(RefreshToken token)
        {
            Tokens.Add(token);
            return Task.CompletedTask;
        }

        public Task<int> RevokeFamilyAsync(Guid familyId, string reason, DateTime nowUtc) =>
            Task.FromResult(Revoke(t => t.FamilyId == familyId, reason, nowUtc));

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, DateTime nowUtc) =>
            Task.FromResult(Revoke(t => t.UserId == userId, reason, nowUtc));

        public Task<int> DeleteExpiredAsync(DateTime olderThanUtc) =>
            Task.FromResult(Tokens.RemoveAll(t => t.ExpiresAtUtc < olderThanUtc));

        public Task SaveChangesAsync() => Task.CompletedTask;

        private int Revoke(Func<RefreshToken, bool> match, string reason, DateTime nowUtc)
        {
            var active = Tokens.Where(t => match(t) && t.RevokedAtUtc == null).ToList();
            foreach (var token in active)
            {
                token.RevokedAtUtc = nowUtc;
                token.RevokedReason = reason;
            }
            return active.Count;
        }
    }

    public class FakeUserTokenRepository : IUserTokenRepository
    {
        public List<UserToken> Tokens { get; } = new();

        public Task<UserToken?> GetUsableAsync(Guid userId, UserTokenPurpose purpose, string tokenHash, DateTime nowUtc) =>
            Task.FromResult(Tokens.FirstOrDefault(t =>
                t.UserId == userId && t.Purpose == purpose && t.TokenHash == tokenHash && t.IsUsable(nowUtc)));

        public Task AddAsync(UserToken token)
        {
            Tokens.Add(token);
            return Task.CompletedTask;
        }

        public Task<int> InvalidateAllAsync(Guid userId, UserTokenPurpose purpose, DateTime nowUtc)
        {
            var open = Tokens.Where(t => t.UserId == userId && t.Purpose == purpose && t.ConsumedAtUtc == null).ToList();
            open.ForEach(t => t.ConsumedAtUtc = nowUtc);
            return Task.FromResult(open.Count);
        }

        public Task SaveChangesAsync() => Task.CompletedTask;
    }

    public class FakeEmailQueue : IEmailQueue
    {
        public List<EmailMessage> Sent { get; } = new();
        public void Enqueue(EmailMessage message) => Sent.Add(message);
    }

    // Records the raw tokens that would have gone into email links, so tests can "click" them.
    public class FakeAppLinkBuilder : IAppLinkBuilder
    {
        public string? LastConfirmationToken { get; private set; }
        public string? LastResetToken { get; private set; }

        public string EmailConfirmation(Guid userId, string token)
        {
            LastConfirmationToken = token;
            return $"https://test/confirm-email?userId={userId}&token={token}";
        }

        public string PasswordReset(string email, string token)
        {
            LastResetToken = token;
            return $"https://test/reset-password?email={email}&token={token}";
        }
    }

    public class FakeStampInvalidator : ISecurityStampInvalidator
    {
        public List<Guid> Invalidated { get; } = new();
        public void Invalidate(Guid userId) => Invalidated.Add(userId);
    }

    // Deterministic and fast; the real PBKDF2 hasher has its own test.
    public class FakePasswordService : IPasswordService
    {
        public string Hash(string password) => "hashed:" + password;

        public PasswordCheck Verify(string hash, string password) =>
            hash == "hashed:" + password ? PasswordCheck.Success : PasswordCheck.Failed;
    }
}

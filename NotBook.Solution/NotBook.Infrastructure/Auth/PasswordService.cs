using Microsoft.AspNetCore.Identity;
using NotBook.Application.Auth;

namespace NotBook.Infrastructure.Auth
{
    // ASP.NET Core Identity's hasher on its own: PBKDF2-HMAC-SHA512, random per-password
    // salt, iteration count embedded in the hash (so it can be raised later and old
    // hashes upgraded on next login via SuccessRehashNeeded). The rest of Identity
    // isn't needed.
    public class PasswordService : IPasswordService
    {
        // The hasher's TUser parameter is only there for custom subclasses; the default
        // implementation never reads it.
        private static readonly object Unused = new();
        private readonly PasswordHasher<object> _hasher = new();

        public string Hash(string password) => _hasher.HashPassword(Unused, password);

        public PasswordCheck Verify(string hash, string password) =>
            _hasher.VerifyHashedPassword(Unused, hash, password) switch
            {
                PasswordVerificationResult.Success => PasswordCheck.Success,
                PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SuccessRehashNeeded,
                _ => PasswordCheck.Failed
            };
    }
}

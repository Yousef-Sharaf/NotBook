namespace NotBook.Application.Auth
{
    public enum PasswordCheck
    {
        Failed,
        Success,
        // Correct, but hashed with older parameters: re-hash and save it.
        SuccessRehashNeeded
    }

    // Implemented in Infrastructure with ASP.NET Core Identity's PasswordHasher
    // (PBKDF2-HMAC-SHA512 with a per-password salt), without taking on the rest of Identity.
    public interface IPasswordService
    {
        string Hash(string password);
        PasswordCheck Verify(string hash, string password);
    }

    public static class PasswordPolicy
    {
        public const int MinLength = 8;
        public const int MaxLength = 128;

        // Null if the password is acceptable, otherwise a user-facing reason.
        public static string? Validate(string? password)
        {
            if (string.IsNullOrEmpty(password) || password.Length < MinLength)
                return $"Password must be at least {MinLength} characters.";
            if (password.Length > MaxLength)
                return $"Password must be at most {MaxLength} characters.";
            if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
                return "Password must contain at least one letter and one number.";
            return null;
        }
    }
}

namespace NotBook.Domain.Entities
{
    public class User : BaseEntity
    {
        // Display name (kept as "Username" for schema continuity).
        public string Username { get; set; } = string.Empty;

        public string? Email { get; set; }
        // Upper-invariant copy of Email, the only column uniqueness/lookups use, so
        // "Ann@x.com" and "ann@x.com" can't become two accounts on any database collation.
        public string? NormalizedEmail { get; set; }
        public bool EmailConfirmed { get; set; }

        // Null for guests and Google-only accounts.
        public string? PasswordHash { get; set; }
        public string? GoogleSubject { get; set; }

        public bool IsGuest { get; set; } = false;
        public string Role { get; set; } = UserRoles.User;

        // Lockout: consecutive failed password attempts, and when a lockout ends.
        public int AccessFailedCount { get; set; }
        public DateTime? LockoutEndUtc { get; set; }

        // Rotated on password change / "log out everywhere" / lock. Every access token
        // carries the stamp it was issued with; a mismatch invalidates the token early.
        public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

        public DateTime? LastSeenAtUtc { get; set; }

        //Navigation property
        public ICollection<Session> CreatedSessions { get; set; } = new List<Session>();
        public ICollection<FocusRecord> FocusRecords { get; set; } = new List<FocusRecord>();
        public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();

        public bool IsLockedOut(DateTime nowUtc) => LockoutEndUtc is { } end && end > nowUtc;

        public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();
    }
}

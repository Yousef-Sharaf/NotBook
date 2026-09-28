namespace NotBook.Domain.Entities
{
    public enum UserTokenPurpose
    {
        EmailConfirmation = 1,
        PasswordReset = 2
    }

    // Single-use, expiring token sent by email (confirmation / password reset). As with
    // refresh tokens, only the hash is stored.
    public class UserToken : BaseEntity
    {
        public Guid UserId { get; set; }
        public UserTokenPurpose Purpose { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? ConsumedAtUtc { get; set; }

        public User User { get; set; } = null!;

        public bool IsUsable(DateTime nowUtc) => ConsumedAtUtc == null && ExpiresAtUtc > nowUtc;
    }
}

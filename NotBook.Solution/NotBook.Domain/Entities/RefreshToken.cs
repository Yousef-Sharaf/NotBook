namespace NotBook.Domain.Entities
{
    // Only a SHA-256 hash of the token is stored, never the token itself — a leaked
    // database can't be replayed against /api/auth/refresh.
    //
    // Rotation: every refresh revokes the presented token and issues a new one in the
    // same FamilyId. If an already-rotated (revoked) token is ever presented again, it
    // was stolen and replayed, so the whole family is revoked.
    public class RefreshToken : BaseEntity
    {
        public Guid UserId { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public Guid FamilyId { get; set; }
        public DateTime ExpiresAtUtc { get; set; }

        public DateTime? RevokedAtUtc { get; set; }
        public string? RevokedReason { get; set; }
        public Guid? ReplacedByTokenId { get; set; }

        public string? CreatedByIp { get; set; }
        public string? UserAgent { get; set; }

        public User User { get; set; } = null!;

        public bool IsActive(DateTime nowUtc) => RevokedAtUtc == null && ExpiresAtUtc > nowUtc;
    }
}

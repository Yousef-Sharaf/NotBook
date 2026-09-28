namespace NotBook.Domain.Entities
{
    // One row per user present for a Work phase that completed naturally (not skipped
    // or reset). Recorded for guests too — hidden from them, but kept so a later
    // upgrade to an account preserves their history; deleted along with the guest by
    // the cleanup job if they never upgrade.
    public class FocusRecord : BaseEntity
    {
        public Guid UserId { get; set; }
        public Guid SessionId { get; set; }
        public int WorkMinutes { get; set; }
        public DateTime CompletedAtUtc { get; set; }

        public User User { get; set; } = null!;
    }
}

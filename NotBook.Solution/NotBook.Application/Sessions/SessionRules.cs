namespace NotBook.Application.Sessions
{
    public static class SessionRules
    {
        public static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(15);

        // Enforced from M4 onward; defined here so every milestone that touches
        // capacity shares one constant.
        public const int MaxParticipants = 20;
    }
}

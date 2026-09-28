namespace NotBook.Application.Auth
{
    // Security knobs in one place. Access-token lifetime itself lives in JwtOptions
    // (configurable), since the token generator is the only thing that needs it.
    public static class AuthPolicy
    {
        public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);

        // Two tabs refreshing at the same moment present the same token; the loser
        // sees it already rotated. Inside this window that's treated as a benign race
        // (401, client retries with the new cookie), not as token theft.
        public static readonly TimeSpan RotationGracePeriod = TimeSpan.FromSeconds(30);

        public const int MaxFailedAccessAttempts = 5;
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

        public static readonly TimeSpan EmailConfirmationLifetime = TimeSpan.FromHours(24);
        public static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromHours(1);
    }

    public record ClientInfo(string? IpAddress, string? UserAgent)
    {
        public static readonly ClientInfo Unknown = new(null, null);
    }
}

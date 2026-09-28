namespace NotBook.Application.Auth
{
    // Short, explicit claim names for our own JWTs (not the long standard URIs
    // ASP.NET Core sometimes maps .NET claim types to). MapInboundClaims is turned
    // off in AuthSetup specifically so these come through unchanged.
    public static class NotBookClaimTypes
    {
        public const string Sub = "sub";
        public const string Name = "name";
        public const string IsGuest = "is_guest";
        public const string Role = "role";
        public const string EmailVerified = "email_verified";
        // The user's SecurityStamp at issue time; see SecurityStampValidator.
        public const string Stamp = "stamp";
    }

    public static class NotBookPolicies
    {
        // Any non-guest account (stats, account settings).
        public const string Account = "Account";
        // A non-guest account whose email is confirmed (Google/dev accounts count as
        // confirmed). Required to create sessions.
        public const string VerifiedAccount = "VerifiedAccount";
        public const string Admin = "Admin";
    }
}

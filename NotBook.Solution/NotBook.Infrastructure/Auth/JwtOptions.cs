namespace NotBook.Infrastructure.Auth
{
    public class JwtOptions
    {
        public string Issuer { get; set; } = "NotBook";
        public string Audience { get; set; } = "NotBook";
        // Set via the Jwt__SigningKey environment variable (see .env.example). Never
        // committed. In Development only, a random per-process key is generated if unset.
        public string SigningKey { get; set; } = string.Empty;
        // Short-lived by design: refresh tokens (14 days, rotated) keep users signed in.
        public int AccessTokenMinutes { get; set; } = 15;
    }
}

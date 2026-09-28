namespace NotBook.Infrastructure.Auth
{
    public class GoogleAuthOptions
    {
        // Left empty until the user creates an OAuth 2.0 Client ID in their own Google
        // Cloud Console (Credentials -> Create Credentials -> OAuth client ID -> Web
        // application) and sets it via user-secrets or an environment variable. See
        // README.md for the exact steps. Google sign-in returns a clear 400 until then;
        // guest login and dev-login work fully without it.
        public string ClientId { get; set; } = string.Empty;
    }
}

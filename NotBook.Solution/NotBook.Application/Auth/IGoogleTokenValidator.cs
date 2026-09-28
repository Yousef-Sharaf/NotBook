namespace NotBook.Application.Auth
{
    public record GoogleIdentity(string Subject, string? Email, string? Name, bool EmailVerified = false);

    public interface IGoogleTokenValidator
    {
        // Throws AuthenticationFailedException if the token is invalid/expired, or
        // BusinessRuleException if Google sign-in isn't configured on this server.
        Task<GoogleIdentity> ValidateAsync(string idToken, CancellationToken ct);
    }
}

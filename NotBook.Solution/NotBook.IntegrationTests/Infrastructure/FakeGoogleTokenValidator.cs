using NotBook.Application.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.IntegrationTests.Infrastructure
{
    // Parses "fake:{sub}:{email}:{name}" instead of calling out to Google, so the whole
    // login flow (including the guest-upgrade path) is testable without real credentials.
    public class FakeGoogleTokenValidator : IGoogleTokenValidator
    {
        public Task<GoogleIdentity> ValidateAsync(string idToken, CancellationToken ct)
        {
            var parts = idToken.Split(':', 4);
            if (parts.Length != 4 || parts[0] != "fake")
                throw new AuthenticationFailedException("Invalid Google token");

            var subject = parts[1];
            var email = string.IsNullOrEmpty(parts[2]) ? null : parts[2];
            var name = string.IsNullOrEmpty(parts[3]) ? null : parts[3];

            // Google only issues tokens for verified addresses in the normal flow.
            return Task.FromResult(new GoogleIdentity(subject, email, name, EmailVerified: email != null));
        }
    }
}

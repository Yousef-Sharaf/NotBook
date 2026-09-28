using Google.Apis.Auth;
using Microsoft.Extensions.Options;
using NotBook.Application.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.Infrastructure.Auth
{
    public class GoogleTokenValidator : IGoogleTokenValidator
    {
        private readonly GoogleAuthOptions _options;

        public GoogleTokenValidator(IOptions<GoogleAuthOptions> options)
        {
            _options = options.Value;
        }

        public async Task<GoogleIdentity> ValidateAsync(string idToken, CancellationToken ct)
        {
            // Checked here, not in the controller, so integration tests can swap in a
            // fake validator and exercise the login flow without a real Client ID.
            if (string.IsNullOrWhiteSpace(_options.ClientId))
                throw new BusinessRuleException("Google sign-in is not configured on this server.", "google_not_configured");

            try
            {
                var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = new[] { _options.ClientId }
                });

                return new GoogleIdentity(payload.Subject, payload.Email, payload.Name, payload.EmailVerified);
            }
            catch (InvalidJwtException)
            {
                // Details stay in our logs (via the exception handler), not in the response.
                throw new AuthenticationFailedException("Google sign-in failed. Please try again.", "google_invalid");
            }
        }
    }
}

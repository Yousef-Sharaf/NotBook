using NotBook.Application.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.UnitTests.Fakes
{
    public class FakeGoogleTokenValidator : IGoogleTokenValidator
    {
        private readonly Dictionary<string, GoogleIdentity> _tokens = new();

        public void Register(string token, GoogleIdentity identity) => _tokens[token] = identity;

        public Task<GoogleIdentity> ValidateAsync(string idToken, CancellationToken ct)
        {
            if (_tokens.TryGetValue(idToken, out var identity))
                return Task.FromResult(identity);

            throw new AuthenticationFailedException("Invalid token");
        }
    }
}

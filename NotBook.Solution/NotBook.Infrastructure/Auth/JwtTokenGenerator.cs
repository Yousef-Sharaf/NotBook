using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NotBook.Application.Auth;
using NotBook.Domain.Entities;

namespace NotBook.Infrastructure.Auth
{
    public class JwtTokenGenerator : IJwtTokenGenerator
    {
        private readonly JwtOptions _options;

        public JwtTokenGenerator(IOptions<JwtOptions> options)
        {
            _options = options.Value;
        }

        public IssuedToken Generate(User user)
        {
            // Deliberately real wall-clock time, not the app clock: the JWT bearer
            // handler validates lifetime against real time, and integration tests
            // advance a fake app clock by 25+ minutes.
            var now = DateTime.UtcNow;
            var expires = now.AddMinutes(_options.AccessTokenMinutes);

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = _options.Issuer,
                Audience = _options.Audience,
                IssuedAt = now,
                NotBefore = now,
                Expires = expires,
                SigningCredentials = credentials,
                Claims = new Dictionary<string, object>
                {
                    [NotBookClaimTypes.Sub] = user.Id.ToString(),
                    [NotBookClaimTypes.Name] = user.Username,
                    [NotBookClaimTypes.IsGuest] = user.IsGuest ? "true" : "false",
                    [NotBookClaimTypes.Role] = user.Role,
                    [NotBookClaimTypes.EmailVerified] = user.EmailConfirmed ? "true" : "false",
                    [NotBookClaimTypes.Stamp] = user.SecurityStamp,
                    ["jti"] = Guid.NewGuid().ToString()
                }
            };

            var token = new JsonWebTokenHandler().CreateToken(descriptor);
            return new IssuedToken(token, expires);
        }
    }
}

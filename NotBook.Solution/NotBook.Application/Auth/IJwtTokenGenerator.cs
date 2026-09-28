using NotBook.Domain.Entities;

namespace NotBook.Application.Auth
{
    public record IssuedToken(string Token, DateTime ExpiresAtUtc);

    // Implemented in Infrastructure (it needs a signing key from config), used by
    // AuthService in Application. Same dependency-inversion pattern as the repositories.
    public interface IJwtTokenGenerator
    {
        IssuedToken Generate(User user);
    }
}

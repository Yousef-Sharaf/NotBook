using NotBook.Application.Auth;
using NotBook.Domain.Entities;

namespace NotBook.UnitTests.Fakes
{
    public class FakeJwtTokenGenerator : IJwtTokenGenerator
    {
        public List<User> GeneratedFor { get; } = new();

        public IssuedToken Generate(User user)
        {
            GeneratedFor.Add(user);
            return new IssuedToken($"fake-token-for-{user.Id}", DateTime.UtcNow.AddDays(7));
        }
    }
}

using NotBook.Application.Auth;
using NotBook.Application.Common;
using NotBook.Application.Exceptions;
using NotBook.Infrastructure.Auth;

namespace NotBook.UnitTests.Auth
{
    public class SecurityPrimitivesTests
    {
        [Fact]
        public void PasswordService_HashesWithSalt_AndVerifies()
        {
            var service = new PasswordService();

            var hash1 = service.Hash("Passw0rd!");
            var hash2 = service.Hash("Passw0rd!");

            Assert.NotEqual(hash1, hash2); // random salt per hash
            Assert.Equal(PasswordCheck.Success, service.Verify(hash1, "Passw0rd!"));
            Assert.Equal(PasswordCheck.Failed, service.Verify(hash1, "passw0rd!"));
        }

        [Theory]
        [InlineData("short1", false)]
        [InlineData("onlyletters", false)]
        [InlineData("12345678", false)]
        [InlineData("Passw0rd", true)]
        public void PasswordPolicy_Rules(string password, bool valid)
        {
            Assert.Equal(valid, PasswordPolicy.Validate(password) == null);
        }

        [Fact]
        public void SecureToken_IsRandomAndHashesDeterministically()
        {
            var (raw1, hash1) = SecureToken.Create();
            var (raw2, _) = SecureToken.Create();

            Assert.NotEqual(raw1, raw2);
            Assert.Equal(hash1, SecureToken.Hash(raw1));
            Assert.DoesNotContain('+', raw1); // URL-safe
        }

        [Fact]
        public void SortSpec_ParsesWhitelistedFieldsAndDirection()
        {
            var fallback = new SortSpec("createdAt", true);

            Assert.Equal(new SortSpec("name", true), SortSpec.Parse("-NAME", ["createdAt", "name"], fallback));
            Assert.Equal(new SortSpec("name", false), SortSpec.Parse("name", ["createdAt", "name"], fallback));
            Assert.Equal(fallback, SortSpec.Parse(null, ["createdAt", "name"], fallback));
        }

        [Fact]
        public void SortSpec_UnknownField_Rejected()
        {
            var ex = Assert.Throws<BusinessRuleException>(
                () => SortSpec.Parse("passwordHash", ["createdAt"], new SortSpec("createdAt", true)));
            Assert.Equal("invalid_sort", ex.Code);
        }
    }
}

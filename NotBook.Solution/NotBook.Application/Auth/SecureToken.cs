using System.Security.Cryptography;
using System.Text;

namespace NotBook.Application.Auth
{
    // Opaque bearer secrets (refresh tokens, email links). The raw value goes to the
    // client exactly once; only its SHA-256 hash is persisted, so the database alone
    // is never enough to use one. SHA-256 (not a slow KDF) is right here: the input is
    // 256 bits of randomness, not a guessable password.
    public static class SecureToken
    {
        public static (string Raw, string Hash) Create(int byteLength = 32)
        {
            var raw = Base64UrlEncode(RandomNumberGenerator.GetBytes(byteLength));
            return (raw, Hash(raw));
        }

        public static string Hash(string raw)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(bytes);
        }

        private static string Base64UrlEncode(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}

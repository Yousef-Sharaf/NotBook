using System.Security.Claims;
using NotBook.Application.Auth;
using NotBook.Application.Exceptions;

namespace NotBook.APIs.Auth
{
    public static class ClaimsPrincipalExtensions
    {
        // For [Authorize]-protected endpoints/hub methods, where a missing/malformed
        // sub claim means something is wrong with the token itself.
        public static Guid GetUserId(this ClaimsPrincipal user)
        {
            var value = user.FindFirstValue(NotBookClaimTypes.Sub)
                ?? throw new AuthenticationFailedException("Token is missing a user id.");

            if (!Guid.TryParse(value, out var id))
                throw new AuthenticationFailedException("Token contains an invalid user id.");

            return id;
        }

        // For endpoints reachable anonymously (e.g. Google login, which doubles as a
        // guest-upgrade when a guest's token is attached).
        public static Guid? TryGetUserId(this ClaimsPrincipal user)
        {
            var value = user.FindFirstValue(NotBookClaimTypes.Sub);
            return Guid.TryParse(value, out var id) ? id : null;
        }

        public static bool IsGuest(this ClaimsPrincipal user)
            => user.FindFirstValue(NotBookClaimTypes.IsGuest) == "true";
    }
}

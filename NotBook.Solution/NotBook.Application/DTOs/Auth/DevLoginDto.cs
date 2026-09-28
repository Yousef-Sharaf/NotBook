using System.ComponentModel.DataAnnotations;

namespace NotBook.Application.DTOs.Auth
{
    // Only reachable in Development (AuthController returns 404 otherwise).
    public class DevLoginDto
    {
        [Required, StringLength(32, MinimumLength = 1)]
        public string DisplayName { get; set; } = string.Empty;
    }
}

using System.ComponentModel.DataAnnotations;

namespace NotBook.Application.DTOs.Auth
{
    public class GoogleLoginDto
    {
        [Required, StringLength(4096)]
        public string IdToken { get; set; } = string.Empty;
    }

    public class AuthConfigDto
    {
        public string? GoogleClientId { get; set; }
        public bool DevLoginEnabled { get; set; }
    }
}

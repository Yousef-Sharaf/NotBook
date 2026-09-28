using System.ComponentModel.DataAnnotations;

namespace NotBook.Application.DTOs.Auth
{
    public class GuestLoginDto
    {
        [Required, StringLength(32, MinimumLength = 1)]
        public string DisplayName { get; set; } = string.Empty;
    }
}

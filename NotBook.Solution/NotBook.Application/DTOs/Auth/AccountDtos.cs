using System.ComponentModel.DataAnnotations;
using NotBook.Application.Validation;

namespace NotBook.Application.DTOs.Auth
{
    public class RegisterDto
    {
        [Required, EmailAddress, StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [Required, Password]
        public string Password { get; set; } = string.Empty;

        [Required, StringLength(32, MinimumLength = 1)]
        public string DisplayName { get; set; } = string.Empty;
    }

    public class LoginDto
    {
        [Required, EmailAddress, StringLength(254)]
        public string Email { get; set; } = string.Empty;

        // No [Password] policy check here on purpose: an old password that predates a
        // policy change must still be able to log in.
        [Required, StringLength(128)]
        public string Password { get; set; } = string.Empty;
    }

    public class ConfirmEmailDto
    {
        [Required]
        public Guid UserId { get; set; }

        [Required, StringLength(200)]
        public string Token { get; set; } = string.Empty;
    }

    public class ForgotPasswordDto
    {
        [Required, EmailAddress, StringLength(254)]
        public string Email { get; set; } = string.Empty;
    }

    public class ResetPasswordDto
    {
        [Required, EmailAddress, StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(200)]
        public string Token { get; set; } = string.Empty;

        [Required, Password]
        public string NewPassword { get; set; } = string.Empty;
    }

    public class ChangePasswordDto
    {
        [Required, StringLength(128)]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, Password]
        public string NewPassword { get; set; } = string.Empty;
    }
}

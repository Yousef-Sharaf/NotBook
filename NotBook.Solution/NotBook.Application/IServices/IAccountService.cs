using NotBook.Application.Auth;
using NotBook.Application.DTOs.Auth;
using NotBook.Domain.Entities;

namespace NotBook.Application.IServices
{
    public interface IAccountService
    {
        // Invalidates any earlier confirmation link and emails a fresh one.
        Task SendEmailConfirmationAsync(User user);
        Task ResendEmailConfirmationAsync(Guid userId);
        Task ConfirmEmailAsync(ConfirmEmailDto dto);

        // Always succeeds from the caller's point of view (no account enumeration).
        Task ForgotPasswordAsync(ForgotPasswordDto dto);

        // Sets the new password and signs the user out everywhere.
        Task ResetPasswordAsync(ResetPasswordDto dto);

        // Sets the new password, signs out every OTHER device, and returns a fresh
        // session for the device that made the change.
        Task<AuthSession> ChangePasswordAsync(Guid userId, ChangePasswordDto dto, ClientInfo client);
    }
}

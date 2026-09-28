using NotBook.Application.DTOs.Auth;
using NotBook.Domain.Entities;

namespace NotBook.Application.Auth
{
    public static class UserMapper
    {
        public static UserDto ToDto(User user) => new()
        {
            Id = user.Id,
            DisplayName = user.Username,
            IsGuest = user.IsGuest,
            Email = user.Email,
            EmailConfirmed = user.EmailConfirmed,
            Role = user.Role,
            HasPassword = user.PasswordHash != null,
            HasGoogle = user.GoogleSubject != null && !user.GoogleSubject.StartsWith("dev|")
        };
    }
}

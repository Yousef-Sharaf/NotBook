namespace NotBook.Application.DTOs.Auth
{
    public class UserDto
    {
        public Guid Id { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public bool IsGuest { get; set; }
        public string? Email { get; set; }
        public bool EmailConfirmed { get; set; }
        public string Role { get; set; } = string.Empty;
        public bool HasPassword { get; set; }
        public bool HasGoogle { get; set; }
    }
}

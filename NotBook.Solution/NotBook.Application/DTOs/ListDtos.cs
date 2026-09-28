using System.ComponentModel.DataAnnotations;
using NotBook.Application.Common;

namespace NotBook.Application.DTOs
{
    public enum SessionStatusFilter { All, Active, Ended }

    // GET /api/sessions/mine — search matches name or join code.
    public class SessionListQuery : PageRequest
    {
        public static readonly string[] SortFields = ["createdAt", "name", "workDuration"];

        public SessionStatusFilter Status { get; set; } = SessionStatusFilter.All;
    }

    public class SessionListItemDto
    {
        public Guid Id { get; set; }
        public string JoinCode { get; set; } = string.Empty;
        public string? Name { get; set; }
        public int WorkDuration { get; set; }
        public int BreakDuration { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? EndedAtUtc { get; set; }
        public bool IsActive => EndedAtUtc == null;
    }

    // GET /api/stats/me/history — search matches the session name.
    public class FocusHistoryQuery : PageRequest
    {
        public static readonly string[] SortFields = ["completedAt", "workMinutes"];

        public DateTime? FromUtc { get; set; }
        public DateTime? ToUtc { get; set; }
    }

    public class FocusRecordDto
    {
        public Guid Id { get; set; }
        public Guid SessionId { get; set; }
        public string? SessionName { get; set; }
        public int WorkMinutes { get; set; }
        public DateTime CompletedAtUtc { get; set; }
    }

    // GET /api/admin/users — search matches display name or email.
    public class UserListQuery : PageRequest
    {
        public static readonly string[] SortFields = ["createdAt", "displayName", "lastSeen"];

        public bool? IsGuest { get; set; }

        [StringLength(20)]
        public string? Role { get; set; }

        public bool? Locked { get; set; }
    }

    public class AdminUserDto
    {
        public Guid Id { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public bool IsGuest { get; set; }
        public string Role { get; set; } = string.Empty;
        public bool EmailConfirmed { get; set; }
        public DateTime? LockoutEndUtc { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastSeenAtUtc { get; set; }
    }

    public class SetRoleDto
    {
        [Required, StringLength(20)]
        public string Role { get; set; } = string.Empty;
    }
}

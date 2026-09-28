using System.ComponentModel.DataAnnotations;

namespace NotBook.Application.DTOs
{
    public class CreateSessionDto
    {
        [StringLength(100)]
        public string? Name { get; set; }

        [Range(25, 480, ErrorMessage = "Work duration must be between 25 and 480 minutes.")]
        public int WorkDuration { get; set; } = 25;

        [Range(0, 90, ErrorMessage = "Break duration must be 90 minutes or less.")]
        public int BreakDuration { get; set; } = 5;
    }
}

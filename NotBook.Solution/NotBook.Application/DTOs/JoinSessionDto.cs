using System.ComponentModel.DataAnnotations;

namespace NotBook.Application.DTOs
{
    // A pure "does this code resolve to an active session?" lookup — it never adds
    // anyone to anything, so it doesn't need who's asking. Actually joining happens
    // over the (authenticated) SessionHub.
    public class JoinSessionDto
    {
        [Required, StringLength(12, MinimumLength = 4)]
        [RegularExpression("^[A-Za-z0-9 ]+$", ErrorMessage = "Join codes contain only letters and numbers.")]
        public string JoinCode { get; set; } = string.Empty;
    }
}

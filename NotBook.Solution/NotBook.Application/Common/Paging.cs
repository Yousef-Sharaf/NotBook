using System.ComponentModel.DataAnnotations;

namespace NotBook.Application.Common
{
    // Query-string shape shared by every list endpoint:
    //   ?page=1&pageSize=20&search=foo&sort=-createdAt
    // `sort` is a single field name, "-" prefix for descending. Each endpoint
    // whitelists which fields it accepts (see SortSpec.Parse).
    public class PageRequest
    {
        public const int MaxPageSize = 100;

        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;

        [Range(1, MaxPageSize)]
        public int PageSize { get; set; } = 20;

        [StringLength(100)]
        public string? Search { get; set; }

        [StringLength(50)]
        public string? Sort { get; set; }

        public int Skip => (Page - 1) * PageSize;
    }

    public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
    {
        public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
        public bool HasNextPage => Page < TotalPages;
    }

    public record SortSpec(string Field, bool Descending)
    {
        // Returns the parsed sort if its field is in `allowed` (case-insensitive),
        // otherwise throws, so a typo'd or malicious sort field is a 400, never a
        // silently ignored parameter or a dynamic-SQL path.
        public static SortSpec Parse(string? raw, IReadOnlyCollection<string> allowed, SortSpec fallback)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return fallback;

            var descending = raw.StartsWith('-');
            var field = raw.TrimStart('-', '+').Trim();

            var match = allowed.FirstOrDefault(a => string.Equals(a, field, StringComparison.OrdinalIgnoreCase));
            if (match == null)
                throw new Exceptions.BusinessRuleException(
                    $"Cannot sort by '{field}'. Allowed: {string.Join(", ", allowed)}.", "invalid_sort");

            return new SortSpec(match, descending);
        }
    }
}

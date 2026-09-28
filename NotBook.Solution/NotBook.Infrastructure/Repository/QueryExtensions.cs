using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NotBook.Application.Common;

namespace NotBook.Infrastructure.Repository
{
    internal static class QueryExtensions
    {
        // Count + one page, both executed in the database.
        public static async Task<PagedResult<T>> ToPagedResultAsync<T>(this IQueryable<T> query, PageRequest page)
        {
            var total = await query.CountAsync();
            var items = await query.Skip(page.Skip).Take(page.PageSize).ToListAsync();
            return new PagedResult<T>(items, page.Page, page.PageSize, total);
        }

        public static IOrderedQueryable<T> OrderByDirection<T, TKey>(
            this IQueryable<T> query, Expression<Func<T, TKey>> key, bool descending) =>
            descending ? query.OrderByDescending(key) : query.OrderBy(key);

        // A LIKE pattern that matches `term` literally anywhere in the value. The user's
        // input is passed as a parameter (no injection); escaping only stops their own
        // % and _ from acting as wildcards.
        public static string ContainsPattern(string term) =>
            "%" + term.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

        public const string LikeEscape = "\\";
    }
}

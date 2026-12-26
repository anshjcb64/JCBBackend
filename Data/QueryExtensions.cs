using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Contracts;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Data
{
    public static class QueryExtensions
    {
        /// <summary>Excludes archived (soft-deleted) master rows.</summary>
        public static IQueryable<T> Active<T>(this IQueryable<T> query) where T : class, ISoftDeletable =>
            query.Where(e => e.DeletedAt == null);

        /// <summary>Applies paging to an ordered query and returns items with the total row count.</summary>
        public static async Task<PagedResult<T>> ToPagedResultAsync<T>(this IQueryable<T> orderedQuery, ListQuery query)
        {
            var paging = query.Paging;
            var total = await orderedQuery.CountAsync();
            var items = await orderedQuery.Skip(paging.Skip).Take(paging.PageSize).ToListAsync();
            return new PagedResult<T>(items, total, paging.Page, paging.PageSize);
        }

        /// <summary>Loads a tracked or untracked row by key or throws 404.</summary>
        public static async Task<T> FindRequiredAsync<T>(this DbSet<T> set, Guid id) where T : class =>
            await set.FindAsync(id) ?? throw new NotFoundException(typeof(T).Name, id);
    }
}

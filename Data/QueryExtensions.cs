using System.Linq.Expressions;
using AshPro.Api.Contracts;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Data
{
    /// <summary>Query building blocks shared by every service.</summary>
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

        /// <summary>
        /// Pages an ordered entity query, then projects only the page. Keeping the projection last lets it call
        /// shared mappers (for example <c>MoneyMapping.ToDto</c>) that EF evaluates while materialising.
        /// </summary>
        public static async Task<PagedResult<TDto>> ToPagedResultAsync<TEntity, TDto>(
            this IQueryable<TEntity> orderedQuery, ListQuery query, Expression<Func<TEntity, TDto>> projection)
        {
            var paging = query.Paging;
            var total = await orderedQuery.CountAsync();
            var items = await orderedQuery.Skip(paging.Skip).Take(paging.PageSize).Select(projection).ToListAsync();
            return new PagedResult<TDto>(items, total, paging.Page, paging.PageSize);
        }

        public static PagedSummaryResult<T, TSummary> WithSummary<T, TSummary>(this PagedResult<T> page, TSummary summary) =>
            new(page.Items, page.TotalCount, page.Page, page.PageSize, summary);

        /// <summary>Loads a row by key or throws 404.</summary>
        public static async Task<T> FindRequiredAsync<T>(this DbSet<T> set, Guid id) where T : class =>
            await set.FindAsync(id) ?? throw new NotFoundException(typeof(T).Name, id);

        // ---- Active master rows by primary key -------------------------------------------------------------

        /// <summary>Filters to the row whose single-column Guid primary key equals <paramref name="id"/>.</summary>
        public static IQueryable<T> WhereKey<T>(this AppDbContext db, IQueryable<T> query, Guid id) where T : class
        {
            var key = db.Model.FindEntityType(typeof(T))?.FindPrimaryKey()?.Properties.Single().Name
                ?? throw new InvalidOperationException($"{typeof(T).Name} has no single-column primary key.");
            return query.Where(e => EF.Property<Guid>(e, key) == id);
        }

        /// <summary>Loads an active (not archived) row for update, or throws 404.</summary>
        public static async Task<T> FindActiveAsync<T>(this AppDbContext db, Guid id) where T : class, ISoftDeletable =>
            await db.WhereKey(db.Set<T>().Active(), id).FirstOrDefaultAsync() ?? throw new NotFoundException(typeof(T).Name, id);

        /// <summary>Loads an active row without tracking (for validation and response data), or throws 404.</summary>
        public static async Task<T> GetActiveAsync<T>(this AppDbContext db, Guid id) where T : class, ISoftDeletable =>
            await db.WhereKey(db.Set<T>().AsNoTracking().Active(), id).FirstOrDefaultAsync() ?? throw new NotFoundException(typeof(T).Name, id);

        /// <summary>Loads an optional reference; null input returns null.</summary>
        public static async Task<T?> GetActiveOrNullAsync<T>(this AppDbContext db, Guid? id) where T : class, ISoftDeletable =>
            id.HasValue ? await db.GetActiveAsync<T>(id.Value) : null;

        /// <summary>Throws 404 unless the referenced active row exists. Null means "not referenced" and passes.</summary>
        public static async Task EnsureActiveAsync<T>(this AppDbContext db, Guid? id) where T : class, ISoftDeletable
        {
            if (id.HasValue && !await db.WhereKey(db.Set<T>().Active(), id.Value).AnyAsync())
            {
                throw new NotFoundException(typeof(T).Name, id.Value);
            }
        }

        // ---- Money movements (money_transaction subtypes) --------------------------------------------------

        public static IQueryable<T> InDateRange<T>(this IQueryable<T> rows, IDateRange range) where T : MoneyTransactionDetail
        {
            if (range.From.HasValue) rows = rows.Where(e => e.Transaction.TxnDate >= range.From);
            if (range.To.HasValue) rows = rows.Where(e => e.Transaction.TxnDate <= range.To);
            return rows;
        }

        public static IQueryable<T> NotCancelled<T>(this IQueryable<T> rows) where T : MoneyTransactionDetail =>
            rows.Where(e => e.Transaction.CancelledAt == null);

        public static IOrderedQueryable<T> NewestFirst<T>(this IQueryable<T> rows) where T : MoneyTransactionDetail =>
            rows.OrderByDescending(e => e.Transaction.TxnDate).ThenByDescending(e => e.Transaction.CreatedAt);

        /// <summary>Count and total of the non-cancelled rows of the whole filtered set.</summary>
        public static async Task<AmountSummary> SummarizeAsync<T>(this IQueryable<T> rows) where T : MoneyTransactionDetail
        {
            var active = rows.NotCancelled();
            return new AmountSummary(await active.CountAsync(), await active.SumAsync(e => (decimal?)e.Transaction.Amount) ?? 0);
        }

        /// <summary>Summary plus newest-first page: the standard response of every money list.</summary>
        public static async Task<PagedSummaryResult<TDto, AmountSummary>> ToMoneyPageAsync<TEntity, TDto>(
            this IQueryable<TEntity> rows, ListQuery query, Expression<Func<TEntity, TDto>> projection) where TEntity : MoneyTransactionDetail
        {
            var summary = await rows.SummarizeAsync();
            return (await rows.NewestFirst().ToPagedResultAsync(query, projection)).WithSummary(summary);
        }
    }
}

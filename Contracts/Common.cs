using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    /// <summary>Standard list envelope.</summary>
    public record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
    {
        public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
    }

    /// <summary>List envelope with aggregates computed over the whole filtered set (not just the page).</summary>
    public record PagedSummaryResult<T, TSummary>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize, TSummary Summary)
        : PagedResult<T>(Items, TotalCount, Page, PageSize);

    public readonly record struct PaginationParams(int Page, int PageSize)
    {
        public const int DefaultPageSize = 25;
        public const int MaxPageSize = 500;
        public int Skip => (Page - 1) * PageSize;
    }

    /// <summary>Paging and free-text search shared by every list endpoint.</summary>
    public class ListQuery
    {
        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;

        [Range(1, PaginationParams.MaxPageSize)]
        public int PageSize { get; set; } = PaginationParams.DefaultPageSize;

        [MaxLength(100)]
        public string? Search { get; set; }

        public PaginationParams Paging => new(Page, PageSize);

        /// <summary>
        /// ILIKE "contains" pattern with LIKE wildcards escaped. EF Core binds it as a SQL parameter,
        /// so user input is never concatenated into SQL.
        /// </summary>
        public string? SearchPattern => string.IsNullOrWhiteSpace(Search)
            ? null
            : $"%{Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
    }

    /// <summary>Inclusive date range; both bounds optional.</summary>
    public interface IDateRange
    {
        DateOnly? From { get; }
        DateOnly? To { get; }
    }

    public class DateRangeListQuery : ListQuery, IDateRange, IValidatableObject
    {
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => DateRangeRules.Validate(this);
    }

    public class DateRangeQuery : IDateRange, IValidatableObject
    {
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => DateRangeRules.Validate(this);
    }

    public static class DateRangeRules
    {
        public static IEnumerable<ValidationResult> Validate(IDateRange range)
        {
            if (range.From.HasValue && range.To.HasValue && range.From > range.To)
            {
                yield return new ValidationResult("'from' must be on or before 'to'.", [nameof(IDateRange.From), nameof(IDateRange.To)]);
            }
        }

        /// <summary>Fills missing bounds with a calendar month: <c>to</c> = end of the current month, <c>from</c> = start of <c>to</c>'s month.</summary>
        public static (DateOnly From, DateOnly To) ResolveMonth(IDateRange range, DateOnly today)
        {
            var to = range.To ?? new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
            return (range.From ?? new DateOnly(to.Year, to.Month, 1), to);
        }

        /// <summary>Fills missing bounds: <c>to</c> = today, <c>from</c> = <paramref name="defaultDays"/> before it.</summary>
        public static (DateOnly From, DateOnly To) Resolve(IDateRange range, int defaultDays, DateOnly today)
        {
            var to = range.To ?? today;
            return (range.From ?? to.AddDays(-defaultDays), to);
        }
    }

    public class CancelRequest
    {
        [Required, MinLength(3), MaxLength(500)]
        public string Reason { get; set; } = string.Empty;
    }

    public class StatusChangeRequest
    {
        [Required, MaxLength(40)]
        public string StatusCode { get; set; } = string.Empty;
    }

    /// <summary>Fields every money movement shares (stored once in money_transaction).</summary>
    public abstract class MoneyFieldsInput
    {
        [Required]
        public DateOnly Date { get; set; }

        [Required, MaxLength(40)]
        public string PaymentModeCode { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? ReferenceNumber { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }

    /// <summary>Money movement whose amount is entered directly.</summary>
    public abstract class MoneyInput : MoneyFieldsInput
    {
        [Range(typeof(decimal), "0.01", "999999999999.99")]
        public decimal Amount { get; set; }
    }

    /// <summary>Money fields as returned to clients.</summary>
    public record MoneyDto(Guid TxnId, DateOnly Date, decimal Amount, string PaymentModeCode, string? ReferenceNumber, string? Remarks, bool IsCancelled, string? CancellationReason);

    public record LookupDto(string Code, string Label);

    public record AmountSummary(int Count, decimal TotalAmount);

    public record CodeCount(string Code, int Count);
}

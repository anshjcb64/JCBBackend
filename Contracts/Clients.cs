using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class CustomerInput
    {
        [Required, MaxLength(120)] public string ContactName { get; set; } = string.Empty;
        [MaxLength(150)] public string? CompanyName { get; set; }
        [Required, MaxLength(16), RegularExpression(Formats.Phone, ErrorMessage = Formats.PhoneMessage)] public string Mobile { get; set; } = string.Empty;
        [MaxLength(300)] public string? BillingAddress { get; set; }
        [MaxLength(15), RegularExpression(Formats.Gstin, ErrorMessage = Formats.GstinMessage)] public string? Gstin { get; set; }
        [MaxLength(40)] public string? PaymentTermCode { get; set; }
        [Range(typeof(decimal), "0", "999999999999")] public decimal OpeningBalance { get; set; }
        /// <summary>Defaults to today when omitted.</summary>
        public DateOnly? OnboardedOn { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public record CustomerDto(
        Guid Id, string ContactName, string? CompanyName, string Mobile, string? BillingAddress, string? Gstin,
        string? PaymentTermCode, decimal OpeningBalance, DateOnly OnboardedOn, string? Notes, decimal TotalBilling, decimal TotalAdvance,
        decimal TotalPayment, decimal Outstanding, DateTime CreatedAt);

    public record CustomerTotals(decimal Billing, decimal Advances, decimal Payments, decimal Outstanding);

    public class CustomerReceiptListQuery : DateRangeListQuery
    {
        public Guid? CustomerId { get; set; }
        [MaxLength(40)] public string? TransactionTypeCode { get; set; }
    }

    public class CreateCustomerReceiptRequest : MoneyInput
    {
        [Required, MaxLength(40)] public string TransactionTypeCode { get; set; } = string.Empty;
        [Required] public Guid CustomerId { get; set; }
        public Guid? SiteId { get; set; }
    }

    public record CustomerReceiptDto(
        Guid Id, string TransactionTypeCode, Guid CustomerId, string CustomerName, Guid? SiteId, string? SiteName, MoneyDto Money);

    /// <summary>From/To (optional) add each site's chakkars and revenue within that period.</summary>
    public class SiteListQuery : DateRangeListQuery
    {
        public Guid? CustomerId { get; set; }
        [MaxLength(40)] public string? StatusCode { get; set; }
        public bool OpenOnly { get; set; }
    }

    public class SiteInput
    {
        [Required] public Guid CustomerId { get; set; }
        [Required, MaxLength(150)] public string SiteName { get; set; } = string.Empty;
        [MaxLength(200)] public string? Location { get; set; }
        public DateOnly? StartDate { get; set; }
        public DateOnly? ExpectedEndDate { get; set; }
        [Range(typeof(decimal), "0", "999999")] public decimal? DistanceKm { get; set; }
        [MaxLength(40)] public string? ContractTypeCode { get; set; }
        [Range(0, int.MaxValue)] public int TargetChakkar { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public class CreateSiteRequest : SiteInput
    {
        /// <summary>Optional first rate, effective from the start date (or today).</summary>
        [Range(typeof(decimal), "0.01", "9999999")] public decimal? InitialRatePerChakkar { get; set; }
    }

    public record SiteDto(
        Guid Id, Guid CustomerId, string CustomerName, string SiteName, string? Location, DateOnly? StartDate,
        DateOnly? ExpectedEndDate, decimal? DistanceKm, string? ContractTypeCode, int TargetChakkar,
        string SiteStatusCode, string? Notes, long CompletedChakkar, long RemainingChakkar, decimal ProgressPercent,
        decimal TotalRevenue, decimal? CurrentRate, long? PeriodChakkars = null, decimal? PeriodRevenue = null);

    public class CreateSiteRateRequest
    {
        [Range(typeof(decimal), "0.01", "9999999")] public decimal RatePerChakkar { get; set; }
        [Required] public DateOnly EffectiveFrom { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public record SiteRateDto(Guid Id, Guid SiteId, decimal RatePerChakkar, DateOnly EffectiveFrom, DateOnly? EffectiveTo, string? Notes);
}

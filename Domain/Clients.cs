namespace AshPro.Api.Domain
{
    public class Customer : AuditedEntity, ISoftDeletable
    {
        public Guid CustomerId { get; set; } = Guid.NewGuid();
        public string ContactName { get; set; } = string.Empty;
        public string? CompanyName { get; set; }
        public string Mobile { get; set; } = string.Empty;
        public string? BillingAddress { get; set; }
        public string? Gstin { get; set; }
        public string? PaymentTermCode { get; set; }
        public decimal OpeningBalance { get; set; }
        /// <summary>Business date the customer was taken on (defaults to today).</summary>
        public DateOnly OnboardedOn { get; set; }
        public string? Notes { get; set; }
        public DateTime? DeletedAt { get; set; }
    }

    public class Site : AuditedEntity, ISoftDeletable
    {
        public Guid SiteId { get; set; } = Guid.NewGuid();
        public Guid CustomerId { get; set; }
        public Customer? Customer { get; set; }
        public string SiteName { get; set; } = string.Empty;
        public string? Location { get; set; }
        public DateOnly? StartDate { get; set; }
        public DateOnly? ExpectedEndDate { get; set; }
        public decimal? DistanceKm { get; set; }
        public string? ContractTypeCode { get; set; }
        public int TargetChakkar { get; set; }
        /// <summary>Defaulted by the database on insert.</summary>
        public string SiteStatusCode { get; set; } = null!;
        public string? Notes { get; set; }
        public DateTime? DeletedAt { get; set; }
        public ICollection<SiteRate> Rates { get; set; } = new List<SiteRate>();
    }

    /// <summary>Immutable rate version; only an open period may be closed.</summary>
    public class SiteRate : ICreationAudited
    {
        public Guid SiteRateId { get; set; } = Guid.NewGuid();
        public Guid SiteId { get; set; }
        public decimal RatePerChakkar { get; set; }
        public DateOnly EffectiveFrom { get; set; }
        public DateOnly? EffectiveTo { get; set; }
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
    }
}

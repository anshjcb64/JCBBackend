namespace AshPro.Api.Domain
{
    /// <summary>A government or external official who is paid money (table <c>officer</c>).</summary>
    public class Officer : AuditedEntity, ISoftDeletable
    {
        public Guid OfficerId { get; set; } = Guid.NewGuid();
        public string FullName { get; set; } = string.Empty;
        public string? Designation { get; set; }
        public string? Department { get; set; }
        public string? Phone { get; set; }
        public string? Notes { get; set; }
        public DateTime? DeletedAt { get; set; }
        public ICollection<OfficerPayment> Payments { get; set; } = new List<OfficerPayment>();
    }
}

namespace AshPro.Api.Domain
{
    /// <summary>A chakkar log entry. Customer, rate and amount are derived (see <see cref="TripBillingView"/>).</summary>
    public class Trip : AuditedEntity, ICancellable
    {
        public Guid TripId { get; set; } = Guid.NewGuid();
        public DateOnly TripDate { get; set; }
        public string ShiftCode { get; set; } = string.Empty;
        public Guid VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public Guid DriverId { get; set; }
        public Driver? Driver { get; set; }
        public Guid SiteId { get; set; }
        public Site? Site { get; set; }
        public int ChakkarCount { get; set; }
        public string? Notes { get; set; }
        public DateTime? CancelledAt { get; set; }
        public Guid? CancelledBy { get; set; }
        public string? CancellationReason { get; set; }
    }
}

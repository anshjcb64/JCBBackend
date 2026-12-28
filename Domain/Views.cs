namespace AshPro.Api.Domain
{
    // Read-only projections of the derived-data views in schema.sql (keyless EF entities).

    public class TripBillingView
    {
        public Guid TripId { get; set; }
        public DateOnly TripDate { get; set; }
        public string ShiftCode { get; set; } = string.Empty;
        public Guid VehicleId { get; set; }
        public Guid DriverId { get; set; }
        public Guid SiteId { get; set; }
        public Guid CustomerId { get; set; }
        public int ChakkarCount { get; set; }
        public decimal ApplicableRate { get; set; }
        public decimal TotalAmount { get; set; }
        public bool IsCancelled { get; set; }
    }

    public class AttendanceWageView
    {
        public Guid DriverAttendanceId { get; set; }
        public Guid DriverId { get; set; }
        public DateOnly WorkDate { get; set; }
        public string AttendanceStatusCode { get; set; } = string.Empty;
        /// <summary>True for any paid status (full or half day).</summary>
        public bool IsPresent { get; set; }
        public Guid? VehicleId { get; set; }
        public string? ShiftCode { get; set; }
        /// <summary>Wage earned for the day: rate in effect × the status's pay fraction.</summary>
        public decimal DailyWage { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal NetPayable { get; set; }
        public long ChakkarCount { get; set; }
    }

    public class DriverCurrentWageView
    {
        public Guid DriverId { get; set; }
        public decimal DailyWage { get; set; }
        public DateOnly EffectiveFrom { get; set; }
    }

    public class LedgerView
    {
        public Guid TxnId { get; set; }
        public DateOnly TxnDate { get; set; }
        public string TransactionTypeCode { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public decimal SignedAmount { get; set; }
        public string PaymentModeCode { get; set; } = string.Empty;
        public string SettlementAccount { get; set; } = string.Empty;
        public string? ReferenceNumber { get; set; }
        public string? Counterparty { get; set; }
        public bool IsCancelled { get; set; }
    }

    public class CustomerBalanceView
    {
        public Guid CustomerId { get; set; }
        public decimal TotalBilling { get; set; }
        public decimal TotalAdvance { get; set; }
        public decimal TotalPayment { get; set; }
        public decimal Outstanding { get; set; }
    }

    public class SiteProgressView
    {
        public Guid SiteId { get; set; }
        public Guid CustomerId { get; set; }
        public int TargetChakkar { get; set; }
        public long CompletedChakkar { get; set; }
        public long RemainingChakkar { get; set; }
        public decimal ProgressPercent { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal? CurrentRate { get; set; }
    }

    public class VehicleOdometerView
    {
        public Guid VehicleId { get; set; }
        public decimal CurrentOdometer { get; set; }
    }

    public class RentalContractBalanceView
    {
        public Guid RentalContractId { get; set; }
        public Guid VehicleId { get; set; }
        public Guid OwnerId { get; set; }
        public decimal AccruedRent { get; set; }
        public decimal AmountPaid { get; set; }
    }
}

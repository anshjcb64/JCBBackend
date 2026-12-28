namespace AshPro.Api.Domain
{
    public class Driver : AuditedEntity, ISoftDeletable
    {
        public Guid DriverId { get; set; } = Guid.NewGuid();
        public string FullName { get; set; } = string.Empty;
        public string Mobile { get; set; } = string.Empty;
        public DateOnly? JoiningDate { get; set; }
        public string? LicenseNumber { get; set; }
        public DateOnly? LicenseExpiry { get; set; }
        public string? Address { get; set; }
        public string? UpiId { get; set; }
        public Guid? AssignedVehicleId { get; set; }
        public Vehicle? AssignedVehicle { get; set; }
        /// <summary>Defaulted by the database on insert.</summary>
        public string DriverStatusCode { get; set; } = null!;
        public string? Notes { get; set; }
        public DateTime? DeletedAt { get; set; }
        public DriverBankAccount? BankAccount { get; set; }
        public ICollection<DriverWageRate> WageRates { get; set; } = new List<DriverWageRate>();
    }

    public class DriverBankAccount
    {
        public Guid DriverId { get; set; }
        public string AccountHolder { get; set; } = string.Empty;
        public string BankName { get; set; } = string.Empty;
        public string AccountNumber { get; set; } = string.Empty;
        public string Ifsc { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; }
    }

    /// <summary>Immutable daily-wage version; only an open period may be closed.</summary>
    public class DriverWageRate : ICreationAudited
    {
        public Guid DriverWageRateId { get; set; } = Guid.NewGuid();
        public Guid DriverId { get; set; }
        public decimal DailyWage { get; set; }
        public DateOnly EffectiveFrom { get; set; }
        public DateOnly? EffectiveTo { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
    }

    public class DriverAttendance : AuditedEntity
    {
        public Guid DriverAttendanceId { get; set; } = Guid.NewGuid();
        public Guid DriverId { get; set; }
        public Driver? Driver { get; set; }
        public DateOnly WorkDate { get; set; }
        public string AttendanceStatusCode { get; set; } = string.Empty;
        public Guid? VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public string? ShiftCode { get; set; }
        public string? Remarks { get; set; }
        public ICollection<AttendanceDeduction> Deductions { get; set; } = new List<AttendanceDeduction>();
    }

    public class AttendanceDeduction
    {
        public Guid DriverAttendanceId { get; set; }
        public string DeductionTypeCode { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }
}

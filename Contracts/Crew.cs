using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class DriverListQuery : ListQuery
    {
        [MaxLength(40)] public string? StatusCode { get; set; }
    }

    public class BankAccountInput
    {
        [Required, MaxLength(120)] public string AccountHolder { get; set; } = string.Empty;
        [Required, MaxLength(120)] public string BankName { get; set; } = string.Empty;
        [Required, RegularExpression(Formats.AccountNumber, ErrorMessage = Formats.AccountNumberMessage)] public string AccountNumber { get; set; } = string.Empty;
        [Required, RegularExpression(Formats.Ifsc, ErrorMessage = Formats.IfscMessage)] public string Ifsc { get; set; } = string.Empty;
    }

    public class DriverInput
    {
        [Required, MaxLength(120)] public string FullName { get; set; } = string.Empty;
        [Required, MaxLength(16), RegularExpression(Formats.Phone, ErrorMessage = Formats.PhoneMessage)] public string Mobile { get; set; } = string.Empty;
        public DateOnly? JoiningDate { get; set; }
        [MaxLength(30)] public string? LicenseNumber { get; set; }
        public DateOnly? LicenseExpiry { get; set; }
        [MaxLength(300)] public string? Address { get; set; }
        [MaxLength(120), RegularExpression(Formats.Upi, ErrorMessage = Formats.UpiMessage)] public string? UpiId { get; set; }
        public Guid? AssignedVehicleId { get; set; }
        [MaxLength(40)] public string? DriverStatusCode { get; set; }
        [Range(typeof(decimal), "0", "9999999")] public decimal DailyWage { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
        public BankAccountInput? BankAccount { get; set; }
    }

    public record BankAccountDto(string AccountHolder, string BankName, string AccountNumberMasked, string Ifsc);

    public record DriverDto(
        Guid Id, string FullName, string Mobile, DateOnly? JoiningDate, string? LicenseNumber, DateOnly? LicenseExpiry,
        string? Address, string? UpiId, Guid? AssignedVehicleId, string? AssignedVehicleRegistration,
        string DriverStatusCode, decimal? DailyWage, string? Notes, BankAccountDto? BankAccount, DateTime CreatedAt);

    /// <summary>One day (<see cref="Date"/>) or a range (<see cref="From"/>–<see cref="To"/>, at most 92 days), optionally for one driver.</summary>
    public class AttendanceQuery : IDateRange, IValidatableObject
    {
        public const int MaxRangeDays = 92;
        public DateOnly? Date { get; set; }
        public DateOnly? From { get; set; }
        public DateOnly? To { get; set; }
        public Guid? DriverId { get; set; }

        public (DateOnly From, DateOnly To) Range => Date is { } d ? (d, d) : (From!.Value, To!.Value);

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Date == null && (From == null || To == null))
            {
                yield return new ValidationResult("Give either 'date' or both 'from' and 'to'.", [nameof(Date)]);
            }
            else if (Date == null && To!.Value.DayNumber - From!.Value.DayNumber > MaxRangeDays)
            {
                yield return new ValidationResult($"The range can be at most {MaxRangeDays} days.", [nameof(From), nameof(To)]);
            }
            foreach (var error in DateRangeRules.Validate(this)) yield return error;
        }
    }

    public class DeductionInput
    {
        [Required, MaxLength(40)] public string DeductionTypeCode { get; set; } = string.Empty;
        [Range(typeof(decimal), "0.01", "9999999")] public decimal Amount { get; set; }
    }

    /// <summary>
    /// Creates or updates a driver's attendance for one day. Fields left null keep their current value on update
    /// (so a one-tap status change does not wipe deductions or remarks); an empty remarks string clears it.
    /// </summary>
    public class MarkAttendanceRequest
    {
        [Required] public Guid DriverId { get; set; }
        [Required] public DateOnly WorkDate { get; set; }
        [Required, MaxLength(40)] public string StatusCode { get; set; } = string.Empty;
        [MaxLength(40)] public string? ShiftCode { get; set; }
        /// <summary>Defaults to the driver's assigned vehicle when a new day is created.</summary>
        public Guid? VehicleId { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
        /// <summary>Replaces the day's deductions when given.</summary>
        [MaxLength(10)] public List<DeductionInput>? Deductions { get; set; }
    }

    public record DeductionDto(string DeductionTypeCode, decimal Amount);

    public record AttendanceDto(
        Guid Id, Guid DriverId, string DriverName, DateOnly WorkDate, string StatusCode, bool IsPresent, Guid? VehicleId,
        string? VehicleRegistration, string? ShiftCode, decimal DailyWage, IReadOnlyList<DeductionDto> Deductions,
        decimal TotalDeductions, decimal NetPayable, long ChakkarCount, string? Remarks);

    /// <summary>
    /// Totals over a set of attendance days. <see cref="ByStatus"/> counts days per attendance status code
    /// (labels come from reference data); <see cref="PaidDays"/> sums pay fractions (full = 1, half = 0.5).
    /// </summary>
    public record AttendanceSummary(int Marked, int Present, int Absent, decimal PaidDays, IReadOnlyList<CodeCount> ByStatus,
        long Chakkars, decimal Wages, decimal NetPayable);

    public record AttendanceDayDto(IReadOnlyList<AttendanceDto> Items, AttendanceSummary Summary);

    public class DriverAdvanceListQuery : DateRangeListQuery
    {
        public Guid? DriverId { get; set; }
    }

    public class CreateDriverAdvanceRequest : MoneyInput
    {
        [Required] public Guid DriverId { get; set; }
        [MaxLength(200)] public string? Reason { get; set; }
    }

    public record DriverAdvanceDto(Guid Id, Guid DriverId, string DriverName, string? Reason, MoneyDto Money);
}

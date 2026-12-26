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
        [Required, RegularExpression("^[0-9]{9,18}$")] public string AccountNumber { get; set; } = string.Empty;
        [Required, RegularExpression("^[A-Z]{4}0[A-Z0-9]{6}$")] public string Ifsc { get; set; } = string.Empty;
    }

    public class DriverInput
    {
        [Required, MaxLength(120)] public string FullName { get; set; } = string.Empty;
        [Required, MaxLength(16)] public string Mobile { get; set; } = string.Empty;
        public DateOnly? JoiningDate { get; set; }
        [MaxLength(30)] public string? LicenseNumber { get; set; }
        public DateOnly? LicenseExpiry { get; set; }
        [MaxLength(300)] public string? Address { get; set; }
        [MaxLength(120)] public string? UpiId { get; set; }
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

    public class AttendanceQuery
    {
        [Required] public DateOnly Date { get; set; }
    }

    public class DeductionInput
    {
        [Required, MaxLength(40)] public string DeductionTypeCode { get; set; } = string.Empty;
        [Range(typeof(decimal), "0.01", "9999999")] public decimal Amount { get; set; }
    }

    public class CreateAttendanceRequest
    {
        [Required] public Guid DriverId { get; set; }
        [Required] public DateOnly WorkDate { get; set; }
        public bool IsPresent { get; set; }
        public Guid? VehicleId { get; set; }
        [Required, MaxLength(40)] public string ShiftCode { get; set; } = string.Empty;
        [MaxLength(500)] public string? Remarks { get; set; }
        [MaxLength(10)] public List<DeductionInput> Deductions { get; set; } = [];
    }

    public record DeductionDto(string DeductionTypeCode, decimal Amount);

    public record AttendanceDto(
        Guid Id, Guid DriverId, string DriverName, DateOnly WorkDate, bool IsPresent, Guid? VehicleId,
        string? VehicleRegistration, string ShiftCode, decimal DailyWage, IReadOnlyList<DeductionDto> Deductions,
        decimal TotalDeductions, decimal NetPayable, long ChakkarCount, string? Remarks);

    public record AttendanceSummary(int Present, int Absent, long Chakkars, decimal NetPayable);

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

using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    // Module reports: every module can be viewed date-wise (from/to, e.g. one month) and per driver, vehicle or officer.

    public class AttendanceReportQuery : DateRangeQuery
    {
        public Guid? DriverId { get; set; }
    }

    public record DriverAttendanceSummaryDto(Guid DriverId, string DriverName, AttendanceSummary Summary);
    public record AttendanceReportDto(DateOnly From, DateOnly To, AttendanceSummary Totals, IReadOnlyList<DriverAttendanceSummaryDto> Drivers);

    public class VehicleReportQuery : DateRangeQuery
    {
        [MaxLength(40)] public string? VehicleTypeCode { get; set; }
        public Guid? VehicleId { get; set; }
    }

    /// <summary>
    /// One vehicle in the range: costs (fuel, vehicle expenses, money given to officers for it) and work
    /// (non-cancelled trips, chakkars and the revenue they billed).
    /// </summary>
    public record VehicleCostDto(
        Guid VehicleId, string RegistrationNumber, string VehicleTypeCode,
        decimal FuelLitres, decimal FuelCost, int FuelEntries, decimal ExpenseAmount, int ExpenseCount, decimal OfficerPayments, decimal Total,
        int TripCount, long Chakkars, decimal Revenue);
    public record VehicleCostReportDto(
        DateOnly From, DateOnly To, decimal FuelLitres, decimal FuelCost, decimal ExpenseAmount, decimal OfficerPayments, decimal Total,
        int TripCount, long Chakkars, decimal Revenue, IReadOnlyList<VehicleCostDto> Vehicles);

    public class DriverAdvanceReportQuery : DateRangeQuery
    {
        public Guid? DriverId { get; set; }
    }

    /// <summary>Advances paid to one driver: in the range and over all time (non-cancelled).</summary>
    public record DriverAdvanceSummaryDto(
        Guid DriverId, string DriverName, Guid? AssignedVehicleId, string? AssignedVehicleRegistration, int Count, decimal Amount,
        decimal OverallAmount, DateOnly? LastAdvanceOn);
    public record DriverAdvanceReportDto(DateOnly From, DateOnly To, decimal Amount, decimal OverallAmount, IReadOnlyList<DriverAdvanceSummaryDto> Drivers);

    public class OfficerReportQuery : DateRangeQuery
    {
        public Guid? OfficerId { get; set; }
    }

    public record OfficerPaymentSummaryDto(Guid OfficerId, string OfficerName, string? Department, int Count, decimal Amount, decimal OverallAmount);
    public record OfficerReportDto(DateOnly From, DateOnly To, decimal Amount, decimal OverallAmount, IReadOnlyList<OfficerPaymentSummaryDto> Officers);

    /// <summary>Dashboard summary for one period (default: the current month).</summary>
    public record PeriodSummaryDto(
        DateOnly From, DateOnly To, AttendanceSummary Attendance, decimal FuelLitres, decimal FuelCost, decimal VehicleExpenses,
        decimal OfficerPayments, decimal OfficerPaymentsOverall, decimal DriverWages, IReadOnlyList<ExpenseLineDto> ExpenseLines,
        decimal TotalExpenses, IReadOnlyList<VehicleCostDto> VehicleCosts);
}

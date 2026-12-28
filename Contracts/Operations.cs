using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class TripListQuery : DateRangeListQuery
    {
        public Guid? VehicleId { get; set; }
        public Guid? DriverId { get; set; }
        public Guid? SiteId { get; set; }
        public Guid? CustomerId { get; set; }
        [MaxLength(40)] public string? ShiftCode { get; set; }
    }

    public class CreateTripRequest
    {
        [Required] public DateOnly TripDate { get; set; }
        [Required, MaxLength(40)] public string ShiftCode { get; set; } = string.Empty;
        [Required] public Guid VehicleId { get; set; }
        [Required] public Guid DriverId { get; set; }
        [Required] public Guid SiteId { get; set; }
        [Range(1, 10000)] public int ChakkarCount { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public record TripDto(
        Guid Id, DateOnly TripDate, string ShiftCode, Guid VehicleId, string VehicleRegistration, Guid DriverId,
        string DriverName, Guid SiteId, string SiteName, Guid CustomerId, string CustomerName, int ChakkarCount,
        decimal ApplicableRate, decimal TotalAmount, string? Notes, bool IsCancelled, string? CancellationReason);

    public record TripSummary(int Count, long Chakkars, decimal Revenue);

    public class FuelPurchaseListQuery : DateRangeListQuery
    {
        public Guid? VehicleId { get; set; }
    }

    public class CreateFuelPurchaseRequest : MoneyFieldsInput
    {
        [Required] public Guid VehicleId { get; set; }
        public Guid? DriverId { get; set; }
        [Required, MaxLength(40)] public string FuelTypeCode { get; set; } = string.Empty;
        [Range(typeof(decimal), "0.001", "9999999")] public decimal Litres { get; set; }
        [Range(typeof(decimal), "0.01", "99999")] public decimal RatePerLitre { get; set; }
        [Range(typeof(decimal), "0", "9999999999")] public decimal? OdometerReading { get; set; }
        [MaxLength(150)] public string? Vendor { get; set; }
    }

    public record FuelPurchaseDto(
        Guid Id, Guid VehicleId, string VehicleRegistration, Guid? DriverId, string? DriverName, string FuelTypeCode,
        decimal Litres, decimal RatePerLitre, decimal? OdometerReading, string? Vendor, MoneyDto Money);

    /// <summary>One day of a fuel sheet. Payment mode and fuel type default to the sheet's values.</summary>
    public class FuelEntryInput
    {
        [Required] public DateOnly Date { get; set; }
        [Range(typeof(decimal), "0.001", "9999999")] public decimal Litres { get; set; }
        [Range(typeof(decimal), "0.01", "99999")] public decimal RatePerLitre { get; set; }
        [MaxLength(40)] public string? PaymentModeCode { get; set; }
        [MaxLength(40)] public string? FuelTypeCode { get; set; }
        [Range(typeof(decimal), "0", "9999999999")] public decimal? OdometerReading { get; set; }
        [MaxLength(100)] public string? ReferenceNumber { get; set; }
        [MaxLength(500)] public string? Remarks { get; set; }
    }

    /// <summary>Several fuel purchases for one vehicle, saved together (all or none).</summary>
    public class CreateFuelSheetRequest
    {
        public const int MaxEntries = 62;
        [Required] public Guid VehicleId { get; set; }
        public Guid? DriverId { get; set; }
        [Required, MaxLength(40)] public string FuelTypeCode { get; set; } = string.Empty;
        [Required, MaxLength(40)] public string PaymentModeCode { get; set; } = string.Empty;
        [MaxLength(150)] public string? Vendor { get; set; }
        [Required, MinLength(1), MaxLength(MaxEntries)] public List<FuelEntryInput> Entries { get; set; } = [];
    }

    public record FuelSummary(int Count, decimal Litres, decimal Cost, decimal AverageRate);

    public class VehicleExpenseListQuery : DateRangeListQuery
    {
        public Guid? VehicleId { get; set; }
    }

    /// <summary>A paid vehicle cost: amount and payment fields plus its expense category and vendor.</summary>
    public class VehicleExpenseInput : MoneyInput
    {
        [Required] public short ExpenseCategoryId { get; set; }
        [MaxLength(300)] public string? Description { get; set; }
        [MaxLength(150)] public string? Vendor { get; set; }
    }

    public class CreateVehicleExpenseRequest : VehicleExpenseInput
    {
        [Required] public Guid VehicleId { get; set; }
    }

    public record VehicleExpenseDto(
        Guid Id, Guid VehicleId, string VehicleRegistration, short ExpenseCategoryId, string CategoryName, string? Description,
        string? Vendor, MoneyDto Money);

    public class CreateGeneralExpenseRequest : MoneyInput
    {
        [Required] public short ExpenseCategoryId { get; set; }
        [MaxLength(300)] public string? Description { get; set; }
    }

    public record GeneralExpenseDto(Guid Id, short ExpenseCategoryId, string CategoryName, string? Description, MoneyDto Money);
}

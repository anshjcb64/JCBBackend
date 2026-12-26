using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class VehicleListQuery : ListQuery
    {
        [MaxLength(40)] public string? StatusCode { get; set; }
        [MaxLength(40)] public string? VehicleTypeCode { get; set; }
        [MaxLength(40)] public string? OwnershipTypeCode { get; set; }
    }

    public class VehicleInput
    {
        [Required, MaxLength(20)] public string RegistrationNumber { get; set; } = string.Empty;
        [Required, MaxLength(40)] public string VehicleTypeCode { get; set; } = string.Empty;
        [Required, MaxLength(40)] public string OwnershipTypeCode { get; set; } = string.Empty;
        [MaxLength(120)] public string? Model { get; set; }
        public DateOnly? PurchaseDate { get; set; }
        [Range(typeof(decimal), "0", "9999999999")] public decimal OpeningOdometer { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public class CreateVehicleRequest : VehicleInput
    {
        /// <summary>Required when the ownership type is rented; creates the first rental contract atomically.</summary>
        public RentalTermsInput? Rental { get; set; }
    }

    public class RentalTermsInput
    {
        [Required, MaxLength(120)] public string OwnerName { get; set; } = string.Empty;
        [MaxLength(16)] public string? OwnerPhone { get; set; }
        [Required, MaxLength(40)] public string RentBasisCode { get; set; } = string.Empty;
        [Range(typeof(decimal), "0.01", "999999999")] public decimal RentRate { get; set; }
        [Required] public DateOnly HiredOn { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public class CreateRentalContractRequest : RentalTermsInput
    {
        [Required] public Guid VehicleId { get; set; }
    }

    public class ReleaseRentalRequest
    {
        [Required] public DateOnly ReleasedOn { get; set; }
    }

    public class RentalPaymentRequest : MoneyInput
    {
    }

    public record ActiveRentalDto(Guid RentalContractId, string OwnerName, string? OwnerPhone);

    public record VehicleDto(
        Guid Id, string RegistrationNumber, string VehicleTypeCode, string OwnershipTypeCode, string? Model,
        DateOnly? PurchaseDate, decimal OpeningOdometer, decimal CurrentOdometer, string VehicleStatusCode,
        string? Notes, DateTime CreatedAt, ActiveRentalDto? ActiveRental);

    public class RentalContractListQuery : ListQuery
    {
        public Guid? VehicleId { get; set; }
        public bool ActiveOnly { get; set; }
    }

    public record RentalContractDto(
        Guid Id, Guid VehicleId, string RegistrationNumber, Guid OwnerId, string OwnerName, string? OwnerPhone,
        string RentBasisCode, decimal RentRate, DateOnly HiredOn, DateOnly? ReleasedOn,
        decimal AccruedRent, decimal AmountPaid, decimal PendingAmount, string? Notes);

    public class VehicleDocumentListQuery : ListQuery
    {
        public Guid? VehicleId { get; set; }
        /// <summary>When set, only documents expiring within this many days (or already expired).</summary>
        [Range(1, 3650)] public int? ExpiringWithinDays { get; set; }
    }

    public class CreateVehicleDocumentRequest
    {
        [Required] public Guid VehicleId { get; set; }
        [Required, MaxLength(40)] public string DocumentTypeCode { get; set; } = string.Empty;
        [Required, MaxLength(100)] public string DocumentNumber { get; set; } = string.Empty;
        public DateOnly? IssueDate { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    public record VehicleDocumentDto(
        Guid Id, Guid VehicleId, string RegistrationNumber, string DocumentTypeCode, string DocumentNumber,
        DateOnly? IssueDate, DateOnly? ExpiryDate, string? Notes, bool IsExpiringSoon);

    public class MaintenanceListQuery : ListQuery
    {
        public Guid? VehicleId { get; set; }
    }

    public class CreateMaintenanceRequest
    {
        [Required] public Guid VehicleId { get; set; }
        [Required, MaxLength(60)] public string MaintenanceType { get; set; } = string.Empty;
        [Required] public DateOnly ServiceDate { get; set; }
        [Range(typeof(decimal), "0", "9999999999")] public decimal? ServiceOdometer { get; set; }
        public DateOnly? NextServiceDate { get; set; }
        [Range(typeof(decimal), "0", "9999999999")] public decimal? NextServiceOdometer { get; set; }
        [MaxLength(500)] public string? Description { get; set; }
        /// <summary>Optional paid cost, recorded as a vehicle expense and linked to this service.</summary>
        public MaintenanceCostInput? Cost { get; set; }
    }

    public class MaintenanceCostInput : MoneyInput
    {
        [Required] public short ExpenseCategoryId { get; set; }
        [MaxLength(150)] public string? Vendor { get; set; }
    }

    public record MaintenanceDto(
        Guid Id, Guid VehicleId, string RegistrationNumber, string MaintenanceType, DateOnly ServiceDate,
        decimal? ServiceOdometer, DateOnly? NextServiceDate, decimal? NextServiceOdometer, string? Description,
        decimal? Cost, bool CostCancelled);
}

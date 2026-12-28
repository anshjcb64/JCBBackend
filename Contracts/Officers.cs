using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class OfficerInput
    {
        [Required, MaxLength(120)] public string FullName { get; set; } = string.Empty;
        [MaxLength(120)] public string? Designation { get; set; }
        [MaxLength(120)] public string? Department { get; set; }
        [MaxLength(16), RegularExpression(Formats.Phone, ErrorMessage = Formats.PhoneMessage)] public string? Phone { get; set; }
        [MaxLength(500)] public string? Notes { get; set; }
    }

    /// <summary>An officer with lifetime totals of the (non-cancelled) money given.</summary>
    public record OfficerDto(
        Guid Id, string FullName, string? Designation, string? Department, string? Phone, string? Notes,
        decimal TotalPaid, int PaymentCount, DateTime CreatedAt);

    public class OfficerPaymentListQuery : DateRangeListQuery
    {
        public Guid? OfficerId { get; set; }
        public Guid? VehicleId { get; set; }
    }

    public class CreateOfficerPaymentRequest : MoneyInput
    {
        [Required] public Guid OfficerId { get; set; }
        [Required, MaxLength(250)] public string Purpose { get; set; } = string.Empty;
        public Guid? VehicleId { get; set; }
    }

    public record OfficerPaymentDto(
        Guid Id, Guid OfficerId, string OfficerName, string Purpose, Guid? VehicleId, string? VehicleRegistration, MoneyDto Money);
}

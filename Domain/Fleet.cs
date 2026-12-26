namespace AshPro.Api.Domain
{
    public class Vehicle : AuditedEntity, ISoftDeletable
    {
        public Guid VehicleId { get; set; } = Guid.NewGuid();
        public string RegistrationNumber { get; set; } = string.Empty;
        public string VehicleTypeCode { get; set; } = string.Empty;
        public string OwnershipTypeCode { get; set; } = string.Empty;
        public string? Model { get; set; }
        public DateOnly? PurchaseDate { get; set; }
        public decimal OpeningOdometer { get; set; }
        /// <summary>Defaulted by the database on insert.</summary>
        public string VehicleStatusCode { get; set; } = null!;
        public string? Notes { get; set; }
        public DateTime? DeletedAt { get; set; }
        public ICollection<RentalContract> RentalContracts { get; set; } = new List<RentalContract>();
    }

    public class VehicleOwner : AuditedEntity
    {
        public Guid OwnerId { get; set; } = Guid.NewGuid();
        public string FullName { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? Address { get; set; }
    }

    public class RentalContract : AuditedEntity
    {
        public Guid RentalContractId { get; set; } = Guid.NewGuid();
        public Guid VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public Guid OwnerId { get; set; }
        public VehicleOwner? Owner { get; set; }
        public string RentBasisCode { get; set; } = string.Empty;
        public decimal RentRate { get; set; }
        public DateOnly HiredOn { get; set; }
        public DateOnly? ReleasedOn { get; set; }
        public string? Notes { get; set; }
    }

    public class VehicleDocument : AuditedEntity
    {
        public Guid VehicleDocumentId { get; set; } = Guid.NewGuid();
        public Guid VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public string DocumentTypeCode { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty;
        public DateOnly? IssueDate { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public string? Notes { get; set; }
    }

    /// <summary>Table <c>maintenance_service</c>. A paid service links to its vehicle expense instead of storing cost twice.</summary>
    public class MaintenanceEntry : AuditedEntity
    {
        public Guid MaintenanceServiceId { get; set; } = Guid.NewGuid();
        public Guid VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public string MaintenanceType { get; set; } = string.Empty;
        public DateOnly ServiceDate { get; set; }
        public decimal? ServiceOdometer { get; set; }
        public DateOnly? NextServiceDate { get; set; }
        public decimal? NextServiceOdometer { get; set; }
        public string? Description { get; set; }
        public Guid? VehicleExpenseTxnId { get; set; }
        public VehicleExpense? VehicleExpense { get; set; }
    }
}

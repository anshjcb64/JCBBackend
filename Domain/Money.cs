namespace AshPro.Api.Domain
{
    /// <summary>Supertype for every money movement; date, amount, mode and reference live only here.</summary>
    public class MoneyTransaction : ICreationAudited, ICancellable
    {
        public Guid TxnId { get; set; } = Guid.NewGuid();
        public string TransactionTypeCode { get; set; } = string.Empty;
        public DateOnly TxnDate { get; set; }
        public decimal Amount { get; set; }
        public string PaymentModeCode { get; set; } = string.Empty;
        public string? ReferenceNumber { get; set; }
        public string? Remarks { get; set; }
        public DateTime? CancelledAt { get; set; }
        public Guid? CancelledBy { get; set; }
        public string? CancellationReason { get; set; }
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
    }

    /// <summary>Common part of every subtype table: PK = FK to the supertype, type pinned by CHECK.</summary>
    public abstract class MoneyTransactionDetail
    {
        public Guid TxnId { get; set; }
        public string TransactionTypeCode { get; set; } = string.Empty;
        public MoneyTransaction Transaction { get; set; } = null!;
    }

    public class CustomerReceipt : MoneyTransactionDetail
    {
        public Guid CustomerId { get; set; }
        public Customer? Customer { get; set; }
        public CustomerReceiptSite? SiteAllocation { get; set; }
    }

    public class CustomerReceiptSite
    {
        public Guid TxnId { get; set; }
        public Guid SiteId { get; set; }
        public Site? Site { get; set; }
    }

    public class DriverAdvance : MoneyTransactionDetail
    {
        public Guid DriverId { get; set; }
        public Driver? Driver { get; set; }
        public string? Reason { get; set; }
    }

    public class RentalPayment : MoneyTransactionDetail
    {
        public Guid RentalContractId { get; set; }
        public RentalContract? RentalContract { get; set; }
    }

    public class FuelPurchase : MoneyTransactionDetail
    {
        public Guid VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public Guid? DriverId { get; set; }
        public Driver? Driver { get; set; }
        public string FuelTypeCode { get; set; } = string.Empty;
        public decimal Litres { get; set; }
        public decimal? OdometerReading { get; set; }
        public string? Vendor { get; set; }
    }

    public class VehicleExpense : MoneyTransactionDetail
    {
        public Guid VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
        public short ExpenseCategoryId { get; set; }
        public string CategoryGroup { get; set; } = string.Empty;
        public ExpenseCategory? ExpenseCategory { get; set; }
        public string? Description { get; set; }
        public string? Vendor { get; set; }
    }

    /// <summary>Money given to an officer; the optional vehicle keeps vehicle-wise cost reports complete.</summary>
    public class OfficerPayment : MoneyTransactionDetail
    {
        public Guid OfficerId { get; set; }
        public Officer? Officer { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public Guid? VehicleId { get; set; }
        public Vehicle? Vehicle { get; set; }
    }

    public class GeneralExpense : MoneyTransactionDetail
    {
        public short ExpenseCategoryId { get; set; }
        public string CategoryGroup { get; set; } = string.Empty;
        public ExpenseCategory? ExpenseCategory { get; set; }
        public string? Description { get; set; }
    }
}

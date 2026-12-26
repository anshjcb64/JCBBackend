using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class LedgerListQuery : DateRangeListQuery
    {
        [MaxLength(40)] public string? PaymentModeCode { get; set; }
        [MaxLength(40)] public string? TransactionTypeCode { get; set; }
        [RegularExpression("^(IN|OUT)$")] public string? Direction { get; set; }
    }

    public record LedgerEntryDto(
        Guid Id, DateOnly Date, string TransactionTypeCode, string Direction, decimal Amount, decimal SignedAmount,
        string PaymentModeCode, string SettlementAccount, string? ReferenceNumber, string? Counterparty);

    public record LedgerSummary(decimal MoneyIn, decimal MoneyOut, decimal Net);

    public record AccountBalanceDto(string SettlementAccount, decimal Balance);

    public record FinancialPositionDto(
        IReadOnlyList<AccountBalanceDto> Liquidity, decimal CustomerReceivable, decimal CustomerAdvances,
        decimal DriverNetWages, decimal DriverAdvancesPaid, decimal RentalPayable);

    public record ExpenseLineDto(string TransactionTypeCode, decimal Amount);

    public record ProfitLossDto(DateOnly From, DateOnly To, decimal Revenue, decimal DriverWages, IReadOnlyList<ExpenseLineDto> ExpenseLines, decimal TotalExpenses, decimal NetProfit);

    public record VehicleProfitabilityDto(
        Guid VehicleId, string RegistrationNumber, string VehicleTypeCode, decimal Revenue, decimal FuelCost,
        decimal VehicleExpenses, decimal OfficialExpenses, decimal DriverWages, decimal TotalExpenses, decimal Profit);

    public record DriverPerformanceDto(
        Guid DriverId, string DriverName, int AttendanceDays, int PresentDays, long Chakkars, decimal AverageChakkarPerDay,
        decimal Wages, decimal Advances, decimal NetPayable);

    public record ExpiringDocumentDto(Guid VehicleId, string RegistrationNumber, string DocumentTypeCode, DateOnly ExpiryDate, bool IsExpired);

    public record SiteProgressDto(Guid SiteId, string SiteName, string CustomerName, int Target, long Completed, decimal ProgressPercent, decimal? CurrentRate);

    /// <summary>Operational snapshot visible to every role.</summary>
    public record OperationsDashboardDto(
        DateOnly Today, long TodayChakkars, long MonthChakkars, int DriversPresent, int DriversAbsent,
        IReadOnlyList<CodeCount> VehiclesByStatus, IReadOnlyList<CodeCount> VehiclesByOwnership,
        IReadOnlyList<CodeCount> SitesByStatus, IReadOnlyList<SiteProgressDto> OpenSites,
        IReadOnlyList<ExpiringDocumentDto> ExpiringDocuments);

    /// <summary>Financial snapshot for roles with FINANCE_VIEW.</summary>
    public record FinanceDashboardDto(decimal LifetimeRevenue, decimal LifetimeExpenses, decimal LifetimeNetProfit, FinancialPositionDto Position);
}

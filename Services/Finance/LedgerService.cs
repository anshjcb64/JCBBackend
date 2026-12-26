using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Finance
{
    public interface ILedgerService
    {
        Task<PagedSummaryResult<LedgerEntryDto, LedgerSummary>> GetEntriesAsync(LedgerListQuery query);
        Task<FinancialPositionDto> GetPositionAsync();
    }

    /// <summary>Unified cash/bank ledger read from v_ledger, plus current receivables and payables.</summary>
    public sealed class LedgerService : ILedgerService
    {
        private readonly AppDbContext _db;

        public LedgerService(AppDbContext db) => _db = db;

        public async Task<PagedSummaryResult<LedgerEntryDto, LedgerSummary>> GetEntriesAsync(LedgerListQuery q)
        {
            var rows = _db.Set<LedgerView>().Where(l => !l.IsCancelled);
            if (q.From.HasValue) rows = rows.Where(l => l.TxnDate >= q.From);
            if (q.To.HasValue) rows = rows.Where(l => l.TxnDate <= q.To);
            if (q.PaymentModeCode != null) rows = rows.Where(l => l.PaymentModeCode == q.PaymentModeCode);
            if (q.TransactionTypeCode != null) rows = rows.Where(l => l.TransactionTypeCode == q.TransactionTypeCode);
            if (q.Direction != null) rows = rows.Where(l => l.Direction == q.Direction);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(l => EF.Functions.ILike(l.Counterparty!, p) || EF.Functions.ILike(l.ReferenceNumber!, p));
            }

            var moneyIn = await rows.Where(l => l.SignedAmount > 0).SumAsync(l => (decimal?)l.SignedAmount) ?? 0;
            var moneyOut = await rows.Where(l => l.SignedAmount < 0).SumAsync(l => (decimal?)-l.SignedAmount) ?? 0;
            var page = await rows.OrderByDescending(l => l.TxnDate)
                .Select(l => new LedgerEntryDto(l.TxnId, l.TxnDate, l.TransactionTypeCode, l.Direction, l.Amount, l.SignedAmount,
                    l.PaymentModeCode, l.SettlementAccount, l.ReferenceNumber, l.Counterparty))
                .ToPagedResultAsync(q);
            return new PagedSummaryResult<LedgerEntryDto, LedgerSummary>(page.Items, page.TotalCount, page.Page, page.PageSize,
                new LedgerSummary(moneyIn, moneyOut, moneyIn - moneyOut));
        }

        public async Task<FinancialPositionDto> GetPositionAsync()
        {
            var liquidity = await _db.Set<LedgerView>().Where(l => !l.IsCancelled)
                .GroupBy(l => l.SettlementAccount)
                .Select(g => new AccountBalanceDto(g.Key, g.Sum(l => l.SignedAmount)))
                .ToListAsync();

            var receivable = await _db.Set<CustomerBalanceView>().SumAsync(c => (decimal?)c.Outstanding) ?? 0;
            var customerAdvances = await _db.Set<CustomerBalanceView>().SumAsync(c => (decimal?)c.TotalAdvance) ?? 0;
            var netWages = await _db.Set<AttendanceWageView>().SumAsync(a => (decimal?)a.NetPayable) ?? 0;
            var advancesPaid = await _db.Set<DriverAdvance>().Where(a => a.Transaction.CancelledAt == null).SumAsync(a => (decimal?)a.Transaction.Amount) ?? 0;
            var rentalPayable = await _db.Set<RentalContractBalanceView>().Where(r => r.AccruedRent > r.AmountPaid)
                .SumAsync(r => (decimal?)(r.AccruedRent - r.AmountPaid)) ?? 0;

            return new FinancialPositionDto(liquidity, receivable, customerAdvances, netWages, advancesPaid, rentalPayable);
        }
    }
}

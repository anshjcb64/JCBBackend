using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Crew
{
    public interface IDriverAdvanceService
    {
        Task<PagedSummaryResult<DriverAdvanceDto, AmountSummary>> GetAllAsync(DriverAdvanceListQuery query);
        Task<DriverAdvanceDto> CreateAsync(CreateDriverAdvanceRequest request);
        Task CancelAsync(Guid id, string reason);
    }

    public sealed class DriverAdvanceService : IDriverAdvanceService
    {
        private static readonly string[] Types = [TransactionTypes.DriverAdvance];
        private readonly AppDbContext _db;
        private readonly IMoneyTransactionService _money;

        public DriverAdvanceService(AppDbContext db, IMoneyTransactionService money)
        {
            _db = db;
            _money = money;
        }

        public async Task<PagedSummaryResult<DriverAdvanceDto, AmountSummary>> GetAllAsync(DriverAdvanceListQuery query)
        {
            var advances = _db.Set<DriverAdvance>().AsNoTracking();
            if (query.DriverId.HasValue) advances = advances.Where(a => a.DriverId == query.DriverId);
            if (query.From.HasValue) advances = advances.Where(a => a.Transaction.TxnDate >= query.From);
            if (query.To.HasValue) advances = advances.Where(a => a.Transaction.TxnDate <= query.To);
            if (query.SearchPattern is { } p)
            {
                advances = advances.Where(a => EF.Functions.ILike(a.Driver!.FullName, p) || EF.Functions.ILike(a.Reason!, p) || EF.Functions.ILike(a.Transaction.ReferenceNumber!, p));
            }

            var active = advances.Where(a => a.Transaction.CancelledAt == null);
            var summary = new AmountSummary(await active.CountAsync(), await active.SumAsync(a => (decimal?)a.Transaction.Amount) ?? 0);
            var page = await advances.OrderByDescending(a => a.Transaction.TxnDate).ThenByDescending(a => a.Transaction.CreatedAt)
                .Select(a => new DriverAdvanceDto(a.TxnId, a.DriverId, a.Driver!.FullName, a.Reason,
                    new MoneyDto(a.TxnId, a.Transaction.TxnDate, a.Transaction.Amount, a.Transaction.PaymentModeCode, a.Transaction.ReferenceNumber,
                        a.Transaction.Remarks, a.Transaction.CancelledAt != null, a.Transaction.CancellationReason)))
                .ToPagedResultAsync(query);
            return new PagedSummaryResult<DriverAdvanceDto, AmountSummary>(page.Items, page.TotalCount, page.Page, page.PageSize, summary);
        }

        public async Task<DriverAdvanceDto> CreateAsync(CreateDriverAdvanceRequest r)
        {
            var driver = await _db.Set<Driver>().AsNoTracking().Active().FirstOrDefaultAsync(d => d.DriverId == r.DriverId)
                ?? throw new NotFoundException("Driver", r.DriverId);
            var txn = await _money.CreateAsync(TransactionTypes.DriverAdvance, r, r.Amount);
            var advance = new DriverAdvance { Transaction = txn, TransactionTypeCode = txn.TransactionTypeCode, DriverId = r.DriverId, Reason = r.Reason.TrimOrNull() };
            _db.Add(advance);
            await _db.SaveChangesAsync();
            return new DriverAdvanceDto(txn.TxnId, driver.DriverId, driver.FullName, advance.Reason, MoneyTransactionService.Map(txn));
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, Types, reason);
    }
}

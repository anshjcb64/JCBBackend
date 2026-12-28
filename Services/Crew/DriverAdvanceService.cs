using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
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

        public Task<PagedSummaryResult<DriverAdvanceDto, AmountSummary>> GetAllAsync(DriverAdvanceListQuery query)
        {
            var advances = _db.Set<DriverAdvance>().AsNoTracking().InDateRange(query);
            if (query.DriverId.HasValue) advances = advances.Where(a => a.DriverId == query.DriverId);
            if (query.SearchPattern is { } p)
            {
                advances = advances.Where(a => EF.Functions.ILike(a.Driver!.FullName, p) || EF.Functions.ILike(a.Reason!, p) || EF.Functions.ILike(a.Transaction.ReferenceNumber!, p));
            }
            return advances.ToMoneyPageAsync(query, a => new DriverAdvanceDto(a.TxnId, a.DriverId, a.Driver!.FullName, a.Reason, a.Transaction.ToDto()));
        }

        public async Task<DriverAdvanceDto> CreateAsync(CreateDriverAdvanceRequest r)
        {
            var driver = await _db.GetActiveAsync<Driver>(r.DriverId);
            var txn = await _money.CreateAsync(TransactionTypes.DriverAdvance, r, r.Amount);
            var advance = new DriverAdvance { Transaction = txn, TransactionTypeCode = txn.TransactionTypeCode, DriverId = r.DriverId, Reason = r.Reason.TrimOrNull() };
            _db.Add(advance);
            await _db.SaveChangesAsync();
            return new DriverAdvanceDto(txn.TxnId, driver.DriverId, driver.FullName, advance.Reason, txn.ToDto());
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, Types, reason);
    }
}

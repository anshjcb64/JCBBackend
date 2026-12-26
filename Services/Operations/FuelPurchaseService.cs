using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Operations
{
    public interface IFuelPurchaseService
    {
        Task<PagedSummaryResult<FuelPurchaseDto, FuelSummary>> GetAllAsync(FuelPurchaseListQuery query);
        Task<FuelPurchaseDto> CreateAsync(CreateFuelPurchaseRequest request);
        Task CancelAsync(Guid id, string reason);
    }

    /// <summary>Fuel purchases store litres and amount; rate per litre is derived (amount ÷ litres).</summary>
    public sealed class FuelPurchaseService : IFuelPurchaseService
    {
        private static readonly string[] Types = [TransactionTypes.FuelPurchase];
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IMoneyTransactionService _money;

        public FuelPurchaseService(AppDbContext db, ILookupValidator lookups, IMoneyTransactionService money)
        {
            _db = db;
            _lookups = lookups;
            _money = money;
        }

        private static IQueryable<FuelPurchaseDto> Project(IQueryable<FuelPurchase> rows) =>
            rows.Select(f => new FuelPurchaseDto(f.TxnId, f.VehicleId, f.Vehicle!.RegistrationNumber, f.DriverId,
                f.Driver != null ? f.Driver.FullName : null, f.FuelTypeCode, f.Litres, Math.Round(f.Transaction.Amount / f.Litres, 2),
                f.OdometerReading, f.Vendor,
                new MoneyDto(f.TxnId, f.Transaction.TxnDate, f.Transaction.Amount, f.Transaction.PaymentModeCode, f.Transaction.ReferenceNumber,
                    f.Transaction.Remarks, f.Transaction.CancelledAt != null, f.Transaction.CancellationReason)));

        public async Task<PagedSummaryResult<FuelPurchaseDto, FuelSummary>> GetAllAsync(FuelPurchaseListQuery q)
        {
            var rows = _db.Set<FuelPurchase>().AsNoTracking();
            if (q.VehicleId.HasValue) rows = rows.Where(f => f.VehicleId == q.VehicleId);
            if (q.From.HasValue) rows = rows.Where(f => f.Transaction.TxnDate >= q.From);
            if (q.To.HasValue) rows = rows.Where(f => f.Transaction.TxnDate <= q.To);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(f => EF.Functions.ILike(f.Vehicle!.RegistrationNumber, p) || EF.Functions.ILike(f.Vendor!, p) || EF.Functions.ILike(f.Driver!.FullName, p));
            }

            var active = rows.Where(f => f.Transaction.CancelledAt == null);
            var litres = await active.SumAsync(f => (decimal?)f.Litres) ?? 0;
            var cost = await active.SumAsync(f => (decimal?)f.Transaction.Amount) ?? 0;
            var summary = new FuelSummary(await active.CountAsync(), litres, cost, litres > 0 ? Math.Round(cost / litres, 2) : 0);

            var page = await Project(rows.OrderByDescending(f => f.Transaction.TxnDate).ThenByDescending(f => f.Transaction.CreatedAt)).ToPagedResultAsync(q);
            return new PagedSummaryResult<FuelPurchaseDto, FuelSummary>(page.Items, page.TotalCount, page.Page, page.PageSize, summary);
        }

        public async Task<FuelPurchaseDto> CreateAsync(CreateFuelPurchaseRequest r)
        {
            await _lookups.RequireAsync(LookupTables.FuelType, r.FuelTypeCode, "fuel type");
            if (!await _db.Set<Vehicle>().Active().AnyAsync(v => v.VehicleId == r.VehicleId)) throw new NotFoundException("Vehicle", r.VehicleId);
            if (r.DriverId.HasValue && !await _db.Set<Driver>().Active().AnyAsync(d => d.DriverId == r.DriverId)) throw new NotFoundException("Driver", r.DriverId.Value);

            var txn = await _money.CreateAsync(TransactionTypes.FuelPurchase, r, r.Litres * r.RatePerLitre);
            _db.Add(new FuelPurchase
            {
                Transaction = txn,
                TransactionTypeCode = txn.TransactionTypeCode,
                VehicleId = r.VehicleId,
                DriverId = r.DriverId,
                FuelTypeCode = r.FuelTypeCode,
                Litres = r.Litres,
                OdometerReading = r.OdometerReading,
                Vendor = r.Vendor.TrimOrNull()
            });
            await _db.SaveChangesAsync();
            return await Project(_db.Set<FuelPurchase>().AsNoTracking().Where(f => f.TxnId == txn.TxnId)).FirstAsync();
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, Types, reason);
    }
}

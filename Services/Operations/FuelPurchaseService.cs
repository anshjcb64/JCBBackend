using System.Linq.Expressions;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Operations
{
    public interface IFuelPurchaseService
    {
        Task<PagedSummaryResult<FuelPurchaseDto, FuelSummary>> GetAllAsync(FuelPurchaseListQuery query);
        Task<FuelPurchaseDto> CreateAsync(CreateFuelPurchaseRequest request);

        /// <summary>Saves several days of fuel for one vehicle in one transaction (all or none).</summary>
        Task<IReadOnlyList<FuelPurchaseDto>> CreateSheetAsync(CreateFuelSheetRequest request);
        Task CancelAsync(Guid id, string reason);
    }

    /// <summary>Fuel purchases store litres and amount; rate per litre is derived (amount ÷ litres).</summary>
    public sealed class FuelPurchaseService : IFuelPurchaseService
    {
        private static readonly string[] Types = [TransactionTypes.FuelPurchase];

        private static readonly Expression<Func<FuelPurchase, FuelPurchaseDto>> ToDto = f => new FuelPurchaseDto(
            f.TxnId, f.VehicleId, f.Vehicle!.RegistrationNumber, f.DriverId, f.Driver != null ? f.Driver.FullName : null, f.FuelTypeCode,
            f.Litres, Math.Round(f.Transaction.Amount / f.Litres, 2), f.OdometerReading, f.Vendor, f.Transaction.ToDto());

        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IMoneyTransactionService _money;

        public FuelPurchaseService(AppDbContext db, ILookupValidator lookups, IMoneyTransactionService money)
        {
            _db = db;
            _lookups = lookups;
            _money = money;
        }

        public async Task<PagedSummaryResult<FuelPurchaseDto, FuelSummary>> GetAllAsync(FuelPurchaseListQuery q)
        {
            var rows = _db.Set<FuelPurchase>().AsNoTracking().InDateRange(q);
            if (q.VehicleId.HasValue) rows = rows.Where(f => f.VehicleId == q.VehicleId);
            if (q.SearchPattern is { } p)
            {
                rows = rows.Where(f => EF.Functions.ILike(f.Vehicle!.RegistrationNumber, p) || EF.Functions.ILike(f.Vendor!, p) || EF.Functions.ILike(f.Driver!.FullName, p));
            }
            var active = rows.NotCancelled();
            var litres = await active.SumAsync(f => (decimal?)f.Litres) ?? 0;
            var cost = await active.SumAsync(f => (decimal?)f.Transaction.Amount) ?? 0;
            var summary = new FuelSummary(await active.CountAsync(), litres, cost, litres > 0 ? Math.Round(cost / litres, 2) : 0);
            return (await rows.NewestFirst().ToPagedResultAsync(q, ToDto)).WithSummary(summary);
        }

        public async Task<FuelPurchaseDto> CreateAsync(CreateFuelPurchaseRequest r)
        {
            await _db.EnsureActiveAsync<Vehicle>(r.VehicleId);
            await _db.EnsureActiveAsync<Driver>(r.DriverId);
            var id = await StageAsync(r);
            await _db.SaveChangesAsync();
            return await _db.Set<FuelPurchase>().AsNoTracking().Where(f => f.TxnId == id).Select(ToDto).FirstAsync();
        }

        public async Task<IReadOnlyList<FuelPurchaseDto>> CreateSheetAsync(CreateFuelSheetRequest sheet)
        {
            await _db.EnsureActiveAsync<Vehicle>(sheet.VehicleId);
            await _db.EnsureActiveAsync<Driver>(sheet.DriverId);
            var ids = new List<Guid>();
            foreach (var e in sheet.Entries)
            {
                ids.Add(await StageAsync(new CreateFuelPurchaseRequest
                {
                    VehicleId = sheet.VehicleId,
                    DriverId = sheet.DriverId,
                    Vendor = sheet.Vendor,
                    FuelTypeCode = e.FuelTypeCode ?? sheet.FuelTypeCode,
                    PaymentModeCode = e.PaymentModeCode ?? sheet.PaymentModeCode,
                    Date = e.Date,
                    Litres = e.Litres,
                    RatePerLitre = e.RatePerLitre,
                    OdometerReading = e.OdometerReading,
                    ReferenceNumber = e.ReferenceNumber,
                    Remarks = e.Remarks
                }));
            }
            await _db.SaveChangesAsync();
            return await _db.Set<FuelPurchase>().AsNoTracking().Where(f => ids.Contains(f.TxnId))
                .OrderBy(f => f.Transaction.TxnDate).Select(ToDto).ToListAsync();
        }

        /// <summary>Validates the fuel type and stages one purchase (money transaction + detail), not saved.</summary>
        private async Task<Guid> StageAsync(CreateFuelPurchaseRequest r)
        {
            await _lookups.RequireAsync(LookupTables.FuelType, r.FuelTypeCode, "fuel type");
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
            return txn.TxnId;
        }

        public Task CancelAsync(Guid id, string reason) => _money.CancelAsync(id, Types, reason);
    }
}

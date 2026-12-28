using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Finance
{
    public interface IReportService
    {
        Task<ProfitLossDto> GetProfitLossAsync(DateRangeQuery range);
        Task<IReadOnlyList<VehicleProfitabilityDto>> GetVehicleProfitabilityAsync(DateRangeQuery range);
        Task<IReadOnlyList<DriverPerformanceDto>> GetDriverPerformanceAsync(DateRangeQuery range);
    }

    /// <summary>
    /// Reports built from the derived-data views. Expense lines are grouped by transaction type, so adding an expense
    /// type in the database adds a P&amp;L line without code changes. Missing dates use app_setting.default_report_range_days.
    /// </summary>
    public sealed class ReportService : IReportService
    {
        private readonly AppDbContext _db;
        private readonly IAppSettingsProvider _settings;
        private readonly TimeProvider _clock;

        public ReportService(AppDbContext db, IAppSettingsProvider settings, TimeProvider clock)
        {
            _db = db;
            _settings = settings;
            _clock = clock;
        }

        private async Task<(DateOnly From, DateOnly To)> ResolveAsync(DateRangeQuery range) =>
            DateRangeRules.Resolve(range, (await _settings.GetAsync()).DefaultReportRangeDays, _clock.Today());

        public async Task<ProfitLossDto> GetProfitLossAsync(DateRangeQuery range)
        {
            var (from, to) = await ResolveAsync(range);
            var revenue = await _db.Set<TripBillingView>().Where(t => !t.IsCancelled && t.TripDate >= from && t.TripDate <= to)
                .SumAsync(t => (decimal?)t.TotalAmount) ?? 0;
            var wages = await _db.Set<AttendanceWageView>().Where(a => a.WorkDate >= from && a.WorkDate <= to)
                .SumAsync(a => (decimal?)a.DailyWage) ?? 0;

            var expenseTypes = _db.Set<TransactionType>().Where(t => t.IsExpense).Select(t => t.Code);
            var lines = await _db.Set<LedgerView>()
                .Where(l => !l.IsCancelled && l.TxnDate >= from && l.TxnDate <= to && expenseTypes.Contains(l.TransactionTypeCode))
                .GroupBy(l => l.TransactionTypeCode)
                .Select(g => new ExpenseLineDto(g.Key, g.Sum(l => l.Amount)))
                .ToListAsync();

            var totalExpenses = wages + lines.Sum(l => l.Amount);
            return new ProfitLossDto(from, to, revenue, wages, lines, totalExpenses, revenue - totalExpenses);
        }

        public async Task<IReadOnlyList<VehicleProfitabilityDto>> GetVehicleProfitabilityAsync(DateRangeQuery range)
        {
            var (from, to) = await ResolveAsync(range);
            var vehicles = await _db.Set<Vehicle>().AsNoTracking().Active()
                .Select(v => new { v.VehicleId, v.RegistrationNumber, v.VehicleTypeCode }).ToListAsync();

            var revenue = await _db.Set<TripBillingView>().Where(t => !t.IsCancelled && t.TripDate >= from && t.TripDate <= to)
                .GroupBy(t => t.VehicleId).Select(g => new { g.Key, Total = g.Sum(t => t.TotalAmount) }).ToDictionaryAsync(x => x.Key, x => x.Total);
            var fuel = await _db.Set<FuelPurchase>().Where(f => f.Transaction.CancelledAt == null && f.Transaction.TxnDate >= from && f.Transaction.TxnDate <= to)
                .GroupBy(f => f.VehicleId).Select(g => new { g.Key, Total = g.Sum(f => f.Transaction.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Total);
            var expenses = await _db.Set<VehicleExpense>().Where(e => e.Transaction.CancelledAt == null && e.Transaction.TxnDate >= from && e.Transaction.TxnDate <= to)
                .GroupBy(e => e.VehicleId).Select(g => new { g.Key, Total = g.Sum(e => e.Transaction.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Total);
            var officerPayments = await _db.Set<OfficerPayment>().Where(e => e.VehicleId != null && e.Transaction.CancelledAt == null && e.Transaction.TxnDate >= from && e.Transaction.TxnDate <= to)
                .GroupBy(e => e.VehicleId!.Value).Select(g => new { g.Key, Total = g.Sum(e => e.Transaction.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Total);
            var wages = await _db.Set<AttendanceWageView>().Where(a => a.VehicleId != null && a.WorkDate >= from && a.WorkDate <= to)
                .GroupBy(a => a.VehicleId!.Value).Select(g => new { g.Key, Total = g.Sum(a => a.DailyWage) }).ToDictionaryAsync(x => x.Key, x => x.Total);

            return vehicles.Select(v =>
            {
                var rev = revenue.GetValueOrDefault(v.VehicleId);
                var f = fuel.GetValueOrDefault(v.VehicleId);
                var e = expenses.GetValueOrDefault(v.VehicleId);
                var o = officerPayments.GetValueOrDefault(v.VehicleId);
                var w = wages.GetValueOrDefault(v.VehicleId);
                var total = f + e + o + w;
                return new VehicleProfitabilityDto(v.VehicleId, v.RegistrationNumber, v.VehicleTypeCode, rev, f, e, o, w, total, rev - total);
            }).OrderByDescending(v => v.Profit).ToList();
        }

        public async Task<IReadOnlyList<DriverPerformanceDto>> GetDriverPerformanceAsync(DateRangeQuery range)
        {
            var (from, to) = await ResolveAsync(range);
            var drivers = await _db.Set<Driver>().AsNoTracking().Active().Select(d => new { d.DriverId, d.FullName }).ToListAsync();

            var attendance = await _db.Set<AttendanceWageView>().Where(a => a.WorkDate >= from && a.WorkDate <= to)
                .GroupBy(a => a.DriverId)
                .Select(g => new { g.Key, Days = g.Count(), Present = g.Count(a => a.IsPresent), Wages = g.Sum(a => a.DailyWage), Net = g.Sum(a => a.NetPayable) })
                .ToDictionaryAsync(x => x.Key);
            var chakkars = await _db.Set<TripBillingView>().Where(t => !t.IsCancelled && t.TripDate >= from && t.TripDate <= to)
                .GroupBy(t => t.DriverId).Select(g => new { g.Key, Total = g.Sum(t => (long)t.ChakkarCount) }).ToDictionaryAsync(x => x.Key, x => x.Total);
            var advances = await _db.Set<DriverAdvance>().Where(a => a.Transaction.CancelledAt == null && a.Transaction.TxnDate >= from && a.Transaction.TxnDate <= to)
                .GroupBy(a => a.DriverId).Select(g => new { g.Key, Total = g.Sum(a => a.Transaction.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Total);

            return drivers.Select(d =>
            {
                attendance.TryGetValue(d.DriverId, out var att);
                var present = att?.Present ?? 0;
                var total = chakkars.GetValueOrDefault(d.DriverId);
                return new DriverPerformanceDto(d.DriverId, d.FullName, att?.Days ?? 0, present, total,
                    present > 0 ? Math.Round((decimal)total / present, 1) : 0, att?.Wages ?? 0, advances.GetValueOrDefault(d.DriverId), att?.Net ?? 0);
            }).OrderByDescending(d => d.Chakkars).ToList();
        }
    }
}

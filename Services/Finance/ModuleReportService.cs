using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Crew;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Finance
{
    /// <summary>
    /// Date-wise and per-driver / per-vehicle / per-officer reports for the operational modules.
    /// Missing dates default to the current calendar month.
    /// </summary>
    public interface IModuleReportService
    {
        Task<AttendanceReportDto> GetAttendanceAsync(AttendanceReportQuery query);
        Task<VehicleCostReportDto> GetVehicleCostsAsync(VehicleReportQuery query);
        Task<OfficerReportDto> GetOfficerPaymentsAsync(OfficerReportQuery query);
        Task<DriverAdvanceReportDto> GetDriverAdvancesAsync(DriverAdvanceReportQuery query);
    }

    public sealed class ModuleReportService : IModuleReportService
    {
        private readonly AppDbContext _db;
        private readonly TimeProvider _clock;

        public ModuleReportService(AppDbContext db, TimeProvider clock)
        {
            _db = db;
            _clock = clock;
        }

        private (DateOnly From, DateOnly To) Resolve(IDateRange range) => DateRangeRules.ResolveMonth(range, _clock.Today());

        public async Task<AttendanceReportDto> GetAttendanceAsync(AttendanceReportQuery q)
        {
            var (from, to) = Resolve(q);
            var days = _db.Set<AttendanceWageView>().Where(a => a.WorkDate >= from && a.WorkDate <= to);
            var drivers = _db.Set<Driver>().AsNoTracking().Where(d => d.DeletedAt == null || days.Any(a => a.DriverId == d.DriverId));
            if (q.DriverId.HasValue)
            {
                days = days.Where(a => a.DriverId == q.DriverId);
                drivers = drivers.Where(d => d.DriverId == q.DriverId);
            }
            var rows = await days.Select(a => new { a.DriverId, a.AttendanceStatusCode, a.ChakkarCount, a.DailyWage, a.NetPayable }).ToListAsync();
            var people = await drivers.OrderBy(d => d.FullName).Select(d => new { d.DriverId, d.FullName }).ToListAsync();
            var fractions = await _db.Set<AttendanceStatus>().AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.PayFraction);
            var byDriver = rows.ToLookup(r => r.DriverId, r => (r.AttendanceStatusCode, r.ChakkarCount, r.DailyWage, r.NetPayable));

            var perDriver = people
                .Select(p => new DriverAttendanceSummaryDto(p.DriverId, p.FullName, AttendanceTotals.Summarize(byDriver[p.DriverId], fractions)))
                .ToList();
            var totals = AttendanceTotals.Summarize(rows.Select(r => (r.AttendanceStatusCode, r.ChakkarCount, r.DailyWage, r.NetPayable)), fractions);
            return new AttendanceReportDto(from, to, totals, perDriver);
        }

        public async Task<VehicleCostReportDto> GetVehicleCostsAsync(VehicleReportQuery q)
        {
            var (from, to) = Resolve(q);
            var vehicles = _db.Set<Vehicle>().AsNoTracking().Active();
            if (q.VehicleTypeCode != null) vehicles = vehicles.Where(v => v.VehicleTypeCode == q.VehicleTypeCode);
            if (q.VehicleId.HasValue) vehicles = vehicles.Where(v => v.VehicleId == q.VehicleId);
            var list = await vehicles.OrderBy(v => v.RegistrationNumber)
                .Select(v => new { v.VehicleId, v.RegistrationNumber, v.VehicleTypeCode }).ToListAsync();
            var ids = list.Select(v => v.VehicleId).ToList();

            var fuel = await _db.Set<FuelPurchase>().NotCancelled().InDateRange(new Period(from, to)).Where(f => ids.Contains(f.VehicleId))
                .GroupBy(f => f.VehicleId)
                .Select(g => new { g.Key, Litres = g.Sum(f => f.Litres), Cost = g.Sum(f => f.Transaction.Amount), Count = g.Count() })
                .ToDictionaryAsync(x => x.Key);
            var expenses = await _db.Set<VehicleExpense>().NotCancelled().InDateRange(new Period(from, to)).Where(e => ids.Contains(e.VehicleId))
                .GroupBy(e => e.VehicleId)
                .Select(g => new { g.Key, Amount = g.Sum(e => e.Transaction.Amount), Count = g.Count() })
                .ToDictionaryAsync(x => x.Key);
            var officers = await _db.Set<OfficerPayment>().NotCancelled().InDateRange(new Period(from, to))
                .Where(p => p.VehicleId != null && ids.Contains(p.VehicleId.Value))
                .GroupBy(p => p.VehicleId!.Value)
                .Select(g => new { g.Key, Amount = g.Sum(p => p.Transaction.Amount) })
                .ToDictionaryAsync(x => x.Key, x => x.Amount);

            var trips = await _db.Set<TripBillingView>()
                .Where(t => !t.IsCancelled && t.TripDate >= from && t.TripDate <= to && ids.Contains(t.VehicleId))
                .GroupBy(t => t.VehicleId)
                .Select(g => new { g.Key, Count = g.Count(), Chakkars = g.Sum(t => (long)t.ChakkarCount), Revenue = g.Sum(t => t.TotalAmount) })
                .ToDictionaryAsync(x => x.Key);

            var rows = list.Select(v =>
            {
                fuel.TryGetValue(v.VehicleId, out var f);
                trips.TryGetValue(v.VehicleId, out var t);
                expenses.TryGetValue(v.VehicleId, out var e);
                var o = officers.GetValueOrDefault(v.VehicleId);
                var fuelCost = f?.Cost ?? 0;
                var expenseAmount = e?.Amount ?? 0;
                return new VehicleCostDto(v.VehicleId, v.RegistrationNumber, v.VehicleTypeCode, f?.Litres ?? 0, fuelCost, f?.Count ?? 0,
                    expenseAmount, e?.Count ?? 0, o, fuelCost + expenseAmount + o, t?.Count ?? 0, t?.Chakkars ?? 0, t?.Revenue ?? 0);
            }).ToList();
            return new VehicleCostReportDto(from, to, rows.Sum(r => r.FuelLitres), rows.Sum(r => r.FuelCost), rows.Sum(r => r.ExpenseAmount),
                rows.Sum(r => r.OfficerPayments), rows.Sum(r => r.Total), rows.Sum(r => r.TripCount), rows.Sum(r => r.Chakkars),
                rows.Sum(r => r.Revenue), rows);
        }

        public async Task<OfficerReportDto> GetOfficerPaymentsAsync(OfficerReportQuery q)
        {
            var (from, to) = Resolve(q);
            var payments = _db.Set<OfficerPayment>().NotCancelled();
            if (q.OfficerId.HasValue) payments = payments.Where(p => p.OfficerId == q.OfficerId);
            var inRange = await payments.InDateRange(new Period(from, to)).GroupBy(p => p.OfficerId)
                .Select(g => new { g.Key, Amount = g.Sum(p => p.Transaction.Amount), Count = g.Count() }).ToDictionaryAsync(x => x.Key);
            var overall = await payments.GroupBy(p => p.OfficerId)
                .Select(g => new { g.Key, Amount = g.Sum(p => p.Transaction.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Amount);

            var paidIds = overall.Keys.ToList();   // archived officers still appear when they were paid
            var officers = _db.Set<Officer>().AsNoTracking().Where(o => o.DeletedAt == null || paidIds.Contains(o.OfficerId));
            if (q.OfficerId.HasValue) officers = officers.Where(o => o.OfficerId == q.OfficerId);
            var rows = (await officers.OrderBy(o => o.FullName).Select(o => new { o.OfficerId, o.FullName, o.Department }).ToListAsync())
                .Select(o =>
                {
                    inRange.TryGetValue(o.OfficerId, out var r);
                    return new OfficerPaymentSummaryDto(o.OfficerId, o.FullName, o.Department, r?.Count ?? 0, r?.Amount ?? 0, overall.GetValueOrDefault(o.OfficerId));
                }).ToList();
            return new OfficerReportDto(from, to, rows.Sum(r => r.Amount), rows.Sum(r => r.OverallAmount), rows);
        }

        public async Task<DriverAdvanceReportDto> GetDriverAdvancesAsync(DriverAdvanceReportQuery q)
        {
            var (from, to) = Resolve(q);
            var advances = _db.Set<DriverAdvance>().NotCancelled();
            if (q.DriverId.HasValue) advances = advances.Where(a => a.DriverId == q.DriverId);
            var inRange = await advances.InDateRange(new Period(from, to)).GroupBy(a => a.DriverId)
                .Select(g => new { g.Key, Amount = g.Sum(a => a.Transaction.Amount), Count = g.Count() }).ToDictionaryAsync(x => x.Key);
            var overall = await advances.GroupBy(a => a.DriverId)
                .Select(g => new { g.Key, Amount = g.Sum(a => a.Transaction.Amount), Last = g.Max(a => a.Transaction.TxnDate) })
                .ToDictionaryAsync(x => x.Key);

            var paidIds = overall.Keys.ToList();   // archived drivers still appear when they received advances
            var drivers = _db.Set<Driver>().AsNoTracking().Where(d => d.DeletedAt == null || paidIds.Contains(d.DriverId));
            if (q.DriverId.HasValue) drivers = drivers.Where(d => d.DriverId == q.DriverId);
            var rows = (await drivers.OrderBy(d => d.FullName)
                    .Select(d => new { d.DriverId, d.FullName, d.AssignedVehicleId, Registration = d.AssignedVehicle != null ? d.AssignedVehicle.RegistrationNumber : null })
                    .ToListAsync())
                .Select(d =>
                {
                    inRange.TryGetValue(d.DriverId, out var r);
                    overall.TryGetValue(d.DriverId, out var o);
                    return new DriverAdvanceSummaryDto(d.DriverId, d.FullName, d.AssignedVehicleId, d.Registration, r?.Count ?? 0, r?.Amount ?? 0,
                        o?.Amount ?? 0, o?.Last);
                }).ToList();
            return new DriverAdvanceReportDto(from, to, rows.Sum(r => r.Amount), rows.Sum(r => r.OverallAmount), rows);
        }

        private sealed record Period(DateOnly? From, DateOnly? To) : IDateRange;
    }
}

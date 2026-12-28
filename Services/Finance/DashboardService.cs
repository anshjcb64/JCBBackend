using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Finance
{
    public interface IDashboardService
    {
        Task<OperationsDashboardDto> GetOperationsAsync();
        Task<FinanceDashboardDto> GetFinanceAsync();

        /// <summary>Attendance, fuel, vehicle, officer and expense totals for a period (default: current month).</summary>
        Task<PeriodSummaryDto> GetSummaryAsync(DateRangeQuery range);
    }

    /// <summary>Dashboards return counts keyed by status code; the UI labels them from reference data.</summary>
    public sealed class DashboardService : IDashboardService
    {
        private readonly AppDbContext _db;
        private readonly IAppSettingsProvider _settings;
        private readonly ILedgerService _ledger;
        private readonly TimeProvider _clock;
        private readonly IModuleReportService _moduleReports;
        private readonly IReportService _reports;

        public DashboardService(AppDbContext db, IAppSettingsProvider settings, ILedgerService ledger, TimeProvider clock,
            IModuleReportService moduleReports, IReportService reports)
        {
            _db = db;
            _settings = settings;
            _ledger = ledger;
            _clock = clock;
            _moduleReports = moduleReports;
            _reports = reports;
        }

        public async Task<PeriodSummaryDto> GetSummaryAsync(DateRangeQuery range)
        {
            var (from, to) = DateRangeRules.ResolveMonth(range, _clock.Today());
            var period = new DateRangeQuery { From = from, To = to };
            var attendance = await _moduleReports.GetAttendanceAsync(new AttendanceReportQuery { From = from, To = to });
            var vehicles = await _moduleReports.GetVehicleCostsAsync(new VehicleReportQuery { From = from, To = to });
            var officers = await _moduleReports.GetOfficerPaymentsAsync(new OfficerReportQuery { From = from, To = to });
            var pnl = await _reports.GetProfitLossAsync(period);
            return new PeriodSummaryDto(from, to, attendance.Totals, vehicles.FuelLitres, vehicles.FuelCost, vehicles.ExpenseAmount,
                officers.Amount, officers.OverallAmount, pnl.DriverWages, pnl.ExpenseLines, pnl.TotalExpenses,
                vehicles.Vehicles.Where(v => v.Total > 0).OrderByDescending(v => v.Total).ToList());
        }

        public async Task<OperationsDashboardDto> GetOperationsAsync()
        {
            var today = _clock.Today();
            var monthStart = new DateOnly(today.Year, today.Month, 1);
            var trips = _db.Set<TripBillingView>().Where(t => !t.IsCancelled);
            var attendance = await _db.Set<AttendanceWageView>().Where(a => a.WorkDate == today)
                .GroupBy(a => a.IsPresent).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var vehicles = _db.Set<Vehicle>().AsNoTracking().Active();
            var warningCutoff = today.AddDays((await _settings.GetAsync()).DocumentExpiryWarningDays);
            var openStatuses = _db.Set<SiteStatus>().Where(s => s.IsOpen).Select(s => s.Code);

            return new OperationsDashboardDto(
                today,
                await trips.Where(t => t.TripDate == today).SumAsync(t => (long?)t.ChakkarCount) ?? 0,
                await trips.Where(t => t.TripDate >= monthStart && t.TripDate <= today).SumAsync(t => (long?)t.ChakkarCount) ?? 0,
                attendance.GetValueOrDefault(true),
                attendance.GetValueOrDefault(false),
                await vehicles.GroupBy(v => v.VehicleStatusCode).Select(g => new CodeCount(g.Key, g.Count())).ToListAsync(),
                await vehicles.GroupBy(v => v.OwnershipTypeCode).Select(g => new CodeCount(g.Key, g.Count())).ToListAsync(),
                await _db.Set<Site>().AsNoTracking().Active().GroupBy(s => s.SiteStatusCode).Select(g => new CodeCount(g.Key, g.Count())).ToListAsync(),
                await (from s in _db.Set<Site>().AsNoTracking().Active().Where(s => openStatuses.Contains(s.SiteStatusCode))
                       join p in _db.Set<SiteProgressView>() on s.SiteId equals p.SiteId
                       orderby p.ProgressPercent descending
                       select new SiteProgressDto(s.SiteId, s.SiteName, s.Customer!.ContactName, s.TargetChakkar, p.CompletedChakkar, p.ProgressPercent, p.CurrentRate))
                    .ToListAsync(),
                await _db.Set<VehicleDocument>().AsNoTracking()
                    .Where(d => d.Vehicle!.DeletedAt == null && d.ExpiryDate != null && d.ExpiryDate <= warningCutoff)
                    .OrderBy(d => d.ExpiryDate)
                    .Select(d => new ExpiringDocumentDto(d.VehicleId, d.Vehicle!.RegistrationNumber, d.DocumentTypeCode, d.ExpiryDate!.Value, d.ExpiryDate < today))
                    .ToListAsync());
        }

        public async Task<FinanceDashboardDto> GetFinanceAsync()
        {
            var revenue = await _db.Set<TripBillingView>().Where(t => !t.IsCancelled).SumAsync(t => (decimal?)t.TotalAmount) ?? 0;
            var expenseTypes = _db.Set<TransactionType>().Where(t => t.IsExpense).Select(t => t.Code);
            var expenses = (await _db.Set<LedgerView>().Where(l => !l.IsCancelled && expenseTypes.Contains(l.TransactionTypeCode)).SumAsync(l => (decimal?)l.Amount) ?? 0)
                + (await _db.Set<AttendanceWageView>().SumAsync(a => (decimal?)a.DailyWage) ?? 0);
            return new FinanceDashboardDto(revenue, expenses, revenue - expenses, await _ledger.GetPositionAsync());
        }
    }
}

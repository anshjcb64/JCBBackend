using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using AshPro.Api.Services.Finance;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.FinancialTransactions)]
    [RequirePermission(Permissions.FinanceView)]
    public class FinancialTransactionsController : BaseApiController
    {
        private readonly ILedgerService _service;
        public FinancialTransactionsController(ILedgerService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] LedgerListQuery query) => Ok(await _service.GetEntriesAsync(query));

        [HttpGet("position")]
        public async Task<IActionResult> GetPosition() => Ok(await _service.GetPositionAsync());
    }

    [Route(ApiRoutes.Dashboard)]
    public class DashboardController : BaseApiController
    {
        private readonly IDashboardService _service;
        public DashboardController(IDashboardService service) => _service = service;

        [HttpGet("operations")]
        public async Task<IActionResult> GetOperations() => Ok(await _service.GetOperationsAsync());

        [HttpGet("finance"), RequirePermission(Permissions.FinanceView)]
        public async Task<IActionResult> GetFinance() => Ok(await _service.GetFinanceAsync());

        /// <summary>Period summary (default: current month): attendance, fuel, vehicle, officer and expense totals.</summary>
        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary([FromQuery] DateRangeQuery range) => Ok(await _service.GetSummaryAsync(range));
    }

    [Route(ApiRoutes.Reports)]
    [RequirePermission(Permissions.FinanceView)]
    public class ReportsController : BaseApiController
    {
        private readonly IReportService _service;
        public ReportsController(IReportService service) => _service = service;

        [HttpGet("profit-loss")]
        public async Task<IActionResult> GetProfitLoss([FromQuery] DateRangeQuery range) => Ok(await _service.GetProfitLossAsync(range));

        [HttpGet("vehicle-profitability")]
        public async Task<IActionResult> GetVehicleProfitability([FromQuery] DateRangeQuery range) => Ok(await _service.GetVehicleProfitabilityAsync(range));

        [HttpGet("driver-performance")]
        public async Task<IActionResult> GetDriverPerformance([FromQuery] DateRangeQuery range) => Ok(await _service.GetDriverPerformanceAsync(range));
    }

    /// <summary>Module reports (attendance, vehicle costs, officers): same data as the module screens, so DATA_READ is enough.</summary>
    [Route(ApiRoutes.Reports)]
    public class ModuleReportsController : BaseApiController
    {
        private readonly IModuleReportService _service;
        public ModuleReportsController(IModuleReportService service) => _service = service;

        [HttpGet("attendance")]
        public async Task<IActionResult> GetAttendance([FromQuery] AttendanceReportQuery query) => Ok(await _service.GetAttendanceAsync(query));

        [HttpGet("vehicle-costs")]
        public async Task<IActionResult> GetVehicleCosts([FromQuery] VehicleReportQuery query) => Ok(await _service.GetVehicleCostsAsync(query));

        [HttpGet("driver-advances")]
        public async Task<IActionResult> GetDriverAdvances([FromQuery] DriverAdvanceReportQuery query) => Ok(await _service.GetDriverAdvancesAsync(query));

        [HttpGet("officer-payments")]
        public async Task<IActionResult> GetOfficerPayments([FromQuery] OfficerReportQuery query) => Ok(await _service.GetOfficerPaymentsAsync(query));
    }
}

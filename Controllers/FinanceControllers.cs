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
}

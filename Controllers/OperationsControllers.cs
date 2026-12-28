using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using AshPro.Api.Services.Operations;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.Trips)]
    public class TripsController : BaseApiController
    {
        private readonly ITripService _service;
        public TripsController(ITripService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] TripListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateTripRequest request) => Created(await _service.CreateAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request) => await NoContentAfter(_service.CancelAsync(id, request.Reason));
    }

    [Route(ApiRoutes.FuelPurchases)]
    public class FuelPurchasesController : BaseApiController
    {
        private readonly IFuelPurchaseService _service;
        public FuelPurchasesController(IFuelPurchaseService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] FuelPurchaseListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateFuelPurchaseRequest request) => Created(await _service.CreateAsync(request));

        /// <summary>Saves a vehicle's fuel sheet (several days) in one transaction.</summary>
        [HttpPost("sheet"), RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> CreateSheet([FromBody] CreateFuelSheetRequest request) => Created(await _service.CreateSheetAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request) => await NoContentAfter(_service.CancelAsync(id, request.Reason));
    }

    [Route(ApiRoutes.VehicleExpenses)]
    public class VehicleExpensesController : BaseApiController
    {
        private readonly IExpenseService _service;
        public VehicleExpensesController(IExpenseService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] VehicleExpenseListQuery query) => Ok(await _service.GetVehicleExpensesAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateVehicleExpenseRequest request) => Created(await _service.CreateVehicleExpenseAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request) => await NoContentAfter(_service.CancelAsync(TransactionTypes.VehicleExpense, id, request.Reason));
    }

    [Route(ApiRoutes.GeneralExpenses)]
    public class GeneralExpensesController : BaseApiController
    {
        private readonly IExpenseService _service;
        public GeneralExpensesController(IExpenseService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] DateRangeListQuery query) => Ok(await _service.GetGeneralExpensesAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateGeneralExpenseRequest request) => Created(await _service.CreateGeneralExpenseAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request) => await NoContentAfter(_service.CancelAsync(TransactionTypes.GeneralExpense, id, request.Reason));
    }
}

using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using AshPro.Api.Services.Fleet;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.Vehicles)]
    public class VehiclesController : BaseApiController
    {
        private readonly IVehicleService _service;
        public VehiclesController(IVehicleService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] VehicleListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id) => OkOrNotFound(await _service.GetByIdAsync(id));

        [HttpPost, RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Create([FromBody] CreateVehicleRequest request) => Created(await _service.CreateAsync(request));

        [HttpPut("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Update(Guid id, [FromBody] VehicleInput request) => Ok(await _service.UpdateAsync(id, request));

        [HttpPatch("{id:guid}/status"), RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] StatusChangeRequest request)
        {
            await _service.UpdateStatusAsync(id, request.StatusCode);
            return NoContent();
        }

        [HttpDelete("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Archive(Guid id)
        {
            await _service.ArchiveAsync(id);
            return NoContent();
        }
    }

    [Route(ApiRoutes.RentalContracts)]
    public class RentalContractsController : BaseApiController
    {
        private readonly IRentalContractService _service;
        public RentalContractsController(IRentalContractService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] RentalContractListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Create([FromBody] CreateRentalContractRequest request) => Created(await _service.CreateAsync(request));

        [HttpPatch("{id:guid}/release"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Release(Guid id, [FromBody] ReleaseRentalRequest request)
        {
            await _service.ReleaseAsync(id, request.ReleasedOn);
            return NoContent();
        }

        [HttpPost("{id:guid}/payments"), RequirePermission(Permissions.FinancePost)]
        public async Task<IActionResult> AddPayment(Guid id, [FromBody] RentalPaymentRequest request) => Created(await _service.AddPaymentAsync(id, request));
    }

    [Route(ApiRoutes.VehicleDocuments)]
    public class VehicleDocumentsController : BaseApiController
    {
        private readonly IVehicleDocumentService _service;
        public VehicleDocumentsController(IVehicleDocumentService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] VehicleDocumentListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateVehicleDocumentRequest request) => Created(await _service.CreateAsync(request));
    }

    [Route(ApiRoutes.MaintenanceServices)]
    public class MaintenanceServicesController : BaseApiController
    {
        private readonly IMaintenanceRecordService _service;
        public MaintenanceServicesController(IMaintenanceRecordService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] MaintenanceListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateMaintenanceRequest request) => Created(await _service.CreateAsync(request));
    }
}

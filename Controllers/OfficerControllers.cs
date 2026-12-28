using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Officers;
using Microsoft.AspNetCore.Mvc;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.Officers)]
    public class OfficersController : BaseApiController
    {
        private readonly IOfficerService _service;
        public OfficersController(IOfficerService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] ListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id) => OkOrNotFound(await _service.GetByIdAsync(id));

        [HttpPost, RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Create([FromBody] OfficerInput request) => Created(await _service.CreateAsync(request));

        [HttpPut("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Update(Guid id, [FromBody] OfficerInput request) => Ok(await _service.UpdateAsync(id, request));

        [HttpDelete("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Archive(Guid id) => await NoContentAfter(_service.ArchiveAsync(id));
    }

    [Route(ApiRoutes.OfficerPayments)]
    public class OfficerPaymentsController : BaseApiController
    {
        private readonly IOfficerPaymentService _service;
        public OfficerPaymentsController(IOfficerPaymentService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] OfficerPaymentListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateOfficerPaymentRequest request) => Created(await _service.CreateAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request) => await NoContentAfter(_service.CancelAsync(id, request.Reason));
    }
}

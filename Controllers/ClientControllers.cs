using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using AshPro.Api.Services.Clients;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.Customers)]
    public class CustomersController : BaseApiController
    {
        private readonly ICustomerService _service;
        public CustomersController(ICustomerService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] ListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id) => OkOrNotFound(await _service.GetByIdAsync(id));

        [HttpPost, RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Create([FromBody] CustomerInput request) => Created(await _service.CreateAsync(request));

        [HttpPut("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Update(Guid id, [FromBody] CustomerInput request) => Ok(await _service.UpdateAsync(id, request));

        [HttpDelete("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Archive(Guid id)
        {
            await _service.ArchiveAsync(id);
            return NoContent();
        }
    }

    [Route(ApiRoutes.CustomerReceipts)]
    public class CustomerReceiptsController : BaseApiController
    {
        private readonly ICustomerReceiptService _service;
        public CustomerReceiptsController(ICustomerReceiptService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] CustomerReceiptListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateCustomerReceiptRequest request) => Created(await _service.CreateAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request)
        {
            await _service.CancelAsync(id, request.Reason);
            return NoContent();
        }
    }

    [Route(ApiRoutes.Sites)]
    public class SitesController : BaseApiController
    {
        private readonly ISiteService _service;
        public SitesController(ISiteService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] SiteListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id) => OkOrNotFound(await _service.GetByIdAsync(id));

        [HttpPost, RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Create([FromBody] CreateSiteRequest request) => Created(await _service.CreateAsync(request));

        [HttpPut("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Update(Guid id, [FromBody] SiteInput request) => Ok(await _service.UpdateAsync(id, request));

        [HttpPatch("{id:guid}/status"), RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] StatusChangeRequest request)
        {
            await _service.UpdateStatusAsync(id, request.StatusCode);
            return NoContent();
        }

        [HttpGet("{id:guid}/rates")]
        public async Task<IActionResult> GetRates(Guid id) => Ok(await _service.GetRatesAsync(id));

        [HttpPost("{id:guid}/rates"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> AddRate(Guid id, [FromBody] CreateSiteRateRequest request) => Created(await _service.AddRateAsync(id, request));
    }
}

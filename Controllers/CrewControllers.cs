using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using AshPro.Api.Services.Crew;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.Drivers)]
    public class DriversController : BaseApiController
    {
        private readonly IDriverService _service;
        public DriversController(IDriverService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] DriverListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id) => OkOrNotFound(await _service.GetByIdAsync(id));

        [HttpPost, RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Create([FromBody] DriverInput request) => Created(await _service.CreateAsync(request));

        [HttpPut("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Update(Guid id, [FromBody] DriverInput request) => Ok(await _service.UpdateAsync(id, request));

        [HttpDelete("{id:guid}"), RequirePermission(Permissions.MasterDataManage)]
        public async Task<IActionResult> Archive(Guid id)
        {
            await _service.ArchiveAsync(id);
            return NoContent();
        }
    }

    [Route(ApiRoutes.DriverAttendance)]
    public class DriverAttendanceController : BaseApiController
    {
        private readonly IAttendanceService _service;
        public DriverAttendanceController(IAttendanceService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetByDate([FromQuery] AttendanceQuery query) => Ok(await _service.GetByDateAsync(query.Date));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateAttendanceRequest request) => Created(await _service.CreateAsync(request));
    }

    [Route(ApiRoutes.DriverAdvances)]
    public class DriverAdvancesController : BaseApiController
    {
        private readonly IDriverAdvanceService _service;
        public DriverAdvancesController(IDriverAdvanceService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] DriverAdvanceListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost, RequirePermission(Permissions.OperationsWrite)]
        public async Task<IActionResult> Create([FromBody] CreateDriverAdvanceRequest request) => Created(await _service.CreateAsync(request));

        [HttpPatch("{id:guid}/cancel"), RequirePermission(Permissions.RecordsVoid)]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] CancelRequest request)
        {
            await _service.CancelAsync(id, request.Reason);
            return NoContent();
        }
    }
}

using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using AshPro.Api.Services.Admin;

namespace AshPro.Api.Controllers
{
    [Route(ApiRoutes.ReferenceData)]
    public class ReferenceDataController : BaseApiController
    {
        private readonly IReferenceDataService _service;
        public ReferenceDataController(IReferenceDataService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> Get() => Ok(await _service.GetAsync());
    }

    [Route(ApiRoutes.Settings)]
    [RequirePermission(Permissions.SettingsManage)]
    public class SettingsController : BaseApiController
    {
        private readonly ISettingsService _service;
        public SettingsController(ISettingsService service) => _service = service;

        [HttpPut]
        public async Task<IActionResult> Update([FromBody] UpdateSettingsRequest request) => Ok(await _service.UpdateAsync(request));
    }

    [Route(ApiRoutes.ExpenseCategories)]
    [RequirePermission(Permissions.SettingsManage)]
    public class ExpenseCategoriesController : BaseApiController
    {
        private readonly ISettingsService _service;
        public ExpenseCategoriesController(ISettingsService service) => _service = service;

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateExpenseCategoryRequest request) => Created(await _service.CreateCategoryAsync(request));

        [HttpPatch("{id}/toggle-active")]
        public async Task<IActionResult> Toggle(short id)
        {
            await _service.ToggleCategoryAsync(id);
            return NoContent();
        }
    }

    [Route(ApiRoutes.Users)]
    [RequirePermission(Permissions.UsersManage)]
    public class UsersController : BaseApiController
    {
        private readonly IUserService _service;
        public UsersController(IUserService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] ListQuery query) => Ok(await _service.GetAllAsync(query));

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateUserRequest request) => Created(await _service.CreateAsync(request));

        [HttpPatch("{id:guid}/toggle-active")]
        public async Task<IActionResult> ToggleActive(Guid id)
        {
            await _service.ToggleActiveAsync(id);
            return NoContent();
        }
    }

    [Route(ApiRoutes.AuditLogs)]
    [RequirePermission(Permissions.AuditView)]
    public class AuditLogsController : BaseApiController
    {
        private readonly IAuditLogService _service;
        public AuditLogsController(IAuditLogService service) => _service = service;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] AuditLogListQuery query) => Ok(await _service.GetAsync(query));
    }
}

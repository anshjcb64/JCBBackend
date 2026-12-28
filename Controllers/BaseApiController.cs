using AshPro.Api.Constants;
using AshPro.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace AshPro.Api.Controllers
{
    /// <summary>Every API controller requires a signed-in user whose role holds DATA_READ; actions add stricter permissions.</summary>
    [ApiController]
    [Produces("application/json")]
    [RequirePermission(Permissions.DataRead)]
    public abstract class BaseApiController : ControllerBase
    {
        protected IActionResult OkOrNotFound<T>(T? item) where T : class => item == null ? NotFound() : Ok(item);

        protected IActionResult Created<T>(T body) => StatusCode(StatusCodes.Status201Created, body);

        /// <summary>Runs a command that returns nothing and answers 204 No Content.</summary>
        protected async Task<IActionResult> NoContentAfter(Task command)
        {
            await command;
            return NoContent();
        }
    }
}

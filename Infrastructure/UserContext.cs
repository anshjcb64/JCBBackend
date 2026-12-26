using System.Net;
using System.Security.Claims;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Caller identity for the current request.</summary>
    public interface IUserContext
    {
        Guid? UserId { get; }
        string? RoleCode { get; }
        IPAddress? IpAddress { get; }
    }

    public sealed class HttpUserContext : IUserContext
    {
        private readonly IHttpContextAccessor _accessor;

        public HttpUserContext(IHttpContextAccessor accessor) => _accessor = accessor;

        private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

        public Guid? UserId => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        public string? RoleCode => Principal?.FindFirstValue(ClaimTypes.Role);

        public IPAddress? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress;
    }
}

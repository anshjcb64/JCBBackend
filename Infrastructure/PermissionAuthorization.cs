using System.Security.Claims;
using AshPro.Api.Constants;
using AshPro.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Requires the caller's role to hold the given permission code in the role_permission table.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class RequirePermissionAttribute : AuthorizeAttribute
    {
        public RequirePermissionAttribute(string permission) => Policy = SecurityConstants.PermissionPolicyPrefix + permission;
    }

    public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

    /// <summary>Builds "permission:CODE" policies on demand instead of registering one per permission.</summary>
    public sealed class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
    {
        public PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : base(options)
        {
        }

        public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            if (!policyName.StartsWith(SecurityConstants.PermissionPolicyPrefix, StringComparison.Ordinal))
            {
                return await base.GetPolicyAsync(policyName);
            }

            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(policyName[SecurityConstants.PermissionPolicyPrefix.Length..]))
                .Build();
        }
    }

    /// <summary>Role → permission sets, cached briefly so authorization does not hit the database on every request.</summary>
    public interface IPermissionCatalog
    {
        Task<IReadOnlySet<string>> GetPermissionsAsync(string roleCode);
        void Invalidate();
    }

    public sealed class PermissionCatalog : IPermissionCatalog
    {
        private const string CacheKey = "role-permissions";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        private readonly IMemoryCache _cache;
        private readonly IServiceScopeFactory _scopes;

        public PermissionCatalog(IMemoryCache cache, IServiceScopeFactory scopes)
        {
            _cache = cache;
            _scopes = scopes;
        }

        public async Task<IReadOnlySet<string>> GetPermissionsAsync(string roleCode)
        {
            var map = await _cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rows = await db.Set<Domain.RolePermission>().AsNoTracking().ToListAsync();
                return rows.GroupBy(r => r.RoleCode)
                    .ToDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Select(r => r.PermissionCode).ToHashSet());
            });

            return map!.TryGetValue(roleCode, out var permissions) ? permissions : new HashSet<string>();
        }

        public void Invalidate() => _cache.Remove(CacheKey);
    }

    public sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly IPermissionCatalog _catalog;

        public PermissionHandler(IPermissionCatalog catalog) => _catalog = catalog;

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            var role = context.User.FindFirstValue(ClaimTypes.Role);
            if (role != null && (await _catalog.GetPermissionsAsync(role)).Contains(requirement.Permission))
            {
                context.Succeed(requirement);
            }
        }
    }
}

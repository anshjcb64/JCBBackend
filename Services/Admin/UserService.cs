using System.Linq.Expressions;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Auth;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Admin
{
    public interface IUserService
    {
        Task<PagedResult<UserDto>> GetAllAsync(ListQuery query);
        Task<UserDto> CreateAsync(CreateUserRequest request);
        Task ToggleActiveAsync(Guid id);
    }

    public sealed class UserService : IUserService
    {
        private static readonly Expression<Func<AppUser, UserDto>> ToDto =
            u => new UserDto(u.UserId, u.FullName, u.Email, u.Phone, u.RoleCode, u.IsActive, u.CreatedAt);
        private static readonly Func<AppUser, UserDto> MapUser = ToDto.Compile();

        private readonly AppDbContext _db;
        private readonly IUserContext _user;
        private readonly IPermissionCatalog _permissions;
        private readonly IAuditTrail _audit;
        private readonly ILookupValidator _lookups;
        private readonly TimeProvider _clock;

        public UserService(AppDbContext db, IUserContext user, IPermissionCatalog permissions, IAuditTrail audit, ILookupValidator lookups, TimeProvider clock)
        {
            _db = db;
            _user = user;
            _permissions = permissions;
            _audit = audit;
            _lookups = lookups;
            _clock = clock;
        }

        public Task<PagedResult<UserDto>> GetAllAsync(ListQuery query)
        {
            var users = _db.Set<AppUser>().AsNoTracking();
            if (query.SearchPattern is { } p)
            {
                users = users.Where(u => EF.Functions.ILike(u.FullName, p) || EF.Functions.ILike(u.Email, p));
            }
            return users.OrderBy(u => u.FullName).ToPagedResultAsync(query, ToDto);
        }

        public async Task<UserDto> CreateAsync(CreateUserRequest request)
        {
            await _lookups.RequireAsync<Role>(request.RoleCode, "role");
            await EnsureMayManageRoleAsync(request.RoleCode);

            var email = request.Email.NormalizeEmail();
            if (await _db.Set<AppUser>().AnyAsync(u => u.Email == email))
            {
                throw new ConflictException($"A user with email '{email}' already exists.");
            }

            var user = new AppUser
            {
                FullName = request.FullName.Trim(),
                Email = email,
                Phone = request.Phone.TrimOrNull(),
                RoleCode = request.RoleCode,
                PasswordHash = PasswordHasher.Hash(request.Password),
                CreatedAt = _clock.UtcNow()
            };
            _db.Add(user);
            _audit.Record(AuditActions.Create, AuditModules.User, user.UserId, null, new { user.Email, user.RoleCode });
            await _db.SaveChangesAsync();
            return MapUser(user);
        }

        public async Task ToggleActiveAsync(Guid id)
        {
            if (_user.UserId == id)
            {
                throw new BadRequestException("You cannot deactivate your own account.");
            }

            var user = await _db.Set<AppUser>().FindRequiredAsync(id);
            await EnsureMayManageRoleAsync(user.RoleCode);
            user.IsActive = !user.IsActive;
            _audit.Record(AuditActions.StatusChange, AuditModules.User, user.UserId, new { IsActive = !user.IsActive }, new { user.IsActive });
            await _db.SaveChangesAsync();
        }

        /// <summary>Accounts whose role can manage Super Admins may only be managed by holders of that same permission.</summary>
        private async Task EnsureMayManageRoleAsync(string targetRole)
        {
            var targetIsPrivileged = (await _permissions.GetPermissionsAsync(targetRole)).Contains(Permissions.SuperAdminManage);
            var actorIsPrivileged = _user.RoleCode != null
                && (await _permissions.GetPermissionsAsync(_user.RoleCode)).Contains(Permissions.SuperAdminManage);
            if (targetIsPrivileged && !actorIsPrivileged)
            {
                throw new ForbiddenException("Only a Super Admin can create or change Super Admin accounts.");
            }
        }
    }
}

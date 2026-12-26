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
        private readonly AppDbContext _db;
        private readonly IUserContext _user;
        private readonly IPermissionCatalog _permissions;
        private readonly IAuditTrail _audit;

        public UserService(AppDbContext db, IUserContext user, IPermissionCatalog permissions, IAuditTrail audit)
        {
            _db = db;
            _user = user;
            _permissions = permissions;
            _audit = audit;
        }

        public Task<PagedResult<UserDto>> GetAllAsync(ListQuery query)
        {
            var users = _db.Set<AppUser>().AsNoTracking();
            if (query.SearchPattern is { } p)
            {
                users = users.Where(u => EF.Functions.ILike(u.FullName, p) || EF.Functions.ILike(u.Email, p));
            }
            return users.OrderBy(u => u.FullName)
                .Select(u => new UserDto(u.UserId, u.FullName, u.Email, u.Phone, u.RoleCode, u.IsActive, u.CreatedAt))
                .ToPagedResultAsync(query);
        }

        public async Task<UserDto> CreateAsync(CreateUserRequest request)
        {
            if (!await _db.Set<Role>().AnyAsync(r => r.Code == request.RoleCode))
            {
                throw new BadRequestException($"'{request.RoleCode}' is not a valid role.");
            }
            await EnsureMayManageRoleAsync(request.RoleCode);

            var email = AuthService.NormalizeEmail(request.Email);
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
                CreatedAt = DateTime.UtcNow
            };
            _db.Add(user);
            _audit.Record(AuditActions.Create, AuditModules.User, user.UserId, null, new { user.Email, user.RoleCode });
            await _db.SaveChangesAsync();
            return new UserDto(user.UserId, user.FullName, user.Email, user.Phone, user.RoleCode, user.IsActive, user.CreatedAt);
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

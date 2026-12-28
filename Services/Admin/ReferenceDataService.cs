using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Admin
{
    public interface IReferenceDataService
    {
        Task<ReferenceDataDto> GetAsync();
    }

    /// <summary>One call returning every list, label and threshold the UI needs, all from database tables.</summary>
    public sealed class ReferenceDataService : IReferenceDataService
    {
        private readonly AppDbContext _db;
        private readonly IAppSettingsProvider _settings;

        public ReferenceDataService(AppDbContext db, IAppSettingsProvider settings)
        {
            _db = db;
            _settings = settings;
        }

        public async Task<ReferenceDataDto> GetAsync()
        {
            var lookups = new Dictionary<string, IReadOnlyList<LookupDto>>();
            foreach (var table in LookupTables.Simple)
            {
                lookups[table] = await _db.Lookup(table).OrderBy(l => l.SortOrder).ThenBy(l => l.Label)
                    .Select(l => new LookupDto(l.Code, l.Label)).ToListAsync();
            }

            var roles = await _db.Set<Role>().AsNoTracking().OrderBy(r => r.SortOrder)
                .Select(r => new RoleDto(r.Code, r.Label, r.Description, r.Permissions.Select(p => p.PermissionCode).ToList()))
                .ToListAsync();

            return new ReferenceDataDto(
                (await _settings.GetAsync()).ToDto(),
                roles,
                await _db.Set<PaymentMode>().AsNoTracking().OrderBy(m => m.SortOrder).Select(m => new PaymentModeDto(m.Code, m.Label, m.SettlementAccount)).ToListAsync(),
                await _db.Set<TransactionType>().AsNoTracking().OrderBy(t => t.SortOrder).Select(t => new TransactionTypeDto(t.Code, t.Label, t.Direction, t.IsExpense)).ToListAsync(),
                await _db.Set<SiteStatus>().AsNoTracking().OrderBy(s => s.SortOrder).Select(s => new SiteStatusDto(s.Code, s.Label, s.IsOpen)).ToListAsync(),
                await _db.Set<AttendanceStatus>().AsNoTracking().OrderBy(s => s.SortOrder).Select(s => new AttendanceStatusDto(s.Code, s.Label, s.PayFraction)).ToListAsync(),
                await _db.Set<ExpenseCategory>().AsNoTracking().OrderBy(c => c.CategoryGroup).ThenBy(c => c.Name)
                    .Select(c => new ExpenseCategoryDto(c.ExpenseCategoryId, c.CategoryGroup, c.Name, c.IsActive)).ToListAsync(),
                lookups,
                PaginationParams.MaxPageSize,
                PasswordPolicy.MinLength);
        }

    }
}

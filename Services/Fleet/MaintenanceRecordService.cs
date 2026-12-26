using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Fleet
{
    public interface IMaintenanceRecordService
    {
        Task<PagedResult<MaintenanceDto>> GetAllAsync(MaintenanceListQuery query);
        Task<MaintenanceDto> CreateAsync(CreateMaintenanceRequest request);
    }

    public sealed class MaintenanceRecordService : IMaintenanceRecordService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IMoneyTransactionService _money;
        private readonly IAuditTrail _audit;

        public MaintenanceRecordService(AppDbContext db, ILookupValidator lookups, IMoneyTransactionService money, IAuditTrail audit)
        {
            _db = db;
            _lookups = lookups;
            _money = money;
            _audit = audit;
        }

        public Task<PagedResult<MaintenanceDto>> GetAllAsync(MaintenanceListQuery query)
        {
            var entries = _db.Set<MaintenanceEntry>().AsNoTracking();
            if (query.VehicleId.HasValue) entries = entries.Where(m => m.VehicleId == query.VehicleId);
            if (query.SearchPattern is { } p)
            {
                entries = entries.Where(m => EF.Functions.ILike(m.MaintenanceType, p) || EF.Functions.ILike(m.Vehicle!.RegistrationNumber, p));
            }

            return entries.OrderByDescending(m => m.ServiceDate)
                .Select(m => new MaintenanceDto(m.MaintenanceServiceId, m.VehicleId, m.Vehicle!.RegistrationNumber, m.MaintenanceType,
                    m.ServiceDate, m.ServiceOdometer, m.NextServiceDate, m.NextServiceOdometer, m.Description,
                    m.VehicleExpense != null ? m.VehicleExpense.Transaction.Amount : null,
                    m.VehicleExpense != null && m.VehicleExpense.Transaction.CancelledAt != null))
                .ToPagedResultAsync(query);
        }

        public async Task<MaintenanceDto> CreateAsync(CreateMaintenanceRequest r)
        {
            if (!await _db.Set<Vehicle>().Active().AnyAsync(v => v.VehicleId == r.VehicleId)) throw new NotFoundException("Vehicle", r.VehicleId);
            if (r.NextServiceDate.HasValue && r.NextServiceDate < r.ServiceDate) throw new BadRequestException("Next service date cannot be before the service date.");

            var entry = new MaintenanceEntry
            {
                VehicleId = r.VehicleId,
                MaintenanceType = r.MaintenanceType.Trim(),
                ServiceDate = r.ServiceDate,
                ServiceOdometer = r.ServiceOdometer,
                NextServiceDate = r.NextServiceDate,
                NextServiceOdometer = r.NextServiceOdometer,
                Description = r.Description.TrimOrNull()
            };

            if (r.Cost != null)
            {
                var category = await _lookups.RequireExpenseCategoryAsync(r.Cost.ExpenseCategoryId, SchemaValues.ExpenseGroupVehicle);
                var txn = await _money.CreateAsync(TransactionTypes.VehicleExpense, r.Cost, r.Cost.Amount);
                var expense = new VehicleExpense
                {
                    Transaction = txn,
                    TransactionTypeCode = txn.TransactionTypeCode,
                    VehicleId = r.VehicleId,
                    ExpenseCategoryId = category.ExpenseCategoryId,
                    CategoryGroup = category.CategoryGroup,
                    Vendor = r.Cost.Vendor.TrimOrNull()
                };
                _db.Add(expense);
                entry.VehicleExpense = expense;
            }

            _db.Add(entry);
            _audit.Record(AuditActions.Create, AuditModules.Maintenance, entry.MaintenanceServiceId, null, new { entry.VehicleId, entry.MaintenanceType, entry.ServiceDate });
            await _db.SaveChangesAsync();

            var page = await GetAllAsync(new MaintenanceListQuery { VehicleId = r.VehicleId, PageSize = PaginationParams.MaxPageSize });
            return page.Items.First(m => m.Id == entry.MaintenanceServiceId);
        }
    }
}

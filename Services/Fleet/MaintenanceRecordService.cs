using System.Linq.Expressions;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using AshPro.Api.Services.Operations;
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
        private static readonly Expression<Func<MaintenanceEntry, MaintenanceDto>> ToDto = m => new MaintenanceDto(
            m.MaintenanceServiceId, m.VehicleId, m.Vehicle!.RegistrationNumber, m.MaintenanceType, m.ServiceDate, m.ServiceOdometer,
            m.NextServiceDate, m.NextServiceOdometer, m.Description,
            m.VehicleExpense != null ? m.VehicleExpense.Transaction.Amount : null,
            m.VehicleExpense != null && m.VehicleExpense.Transaction.CancelledAt != null);

        private readonly AppDbContext _db;
        private readonly IExpenseService _expenses;
        private readonly IAuditTrail _audit;

        public MaintenanceRecordService(AppDbContext db, IExpenseService expenses, IAuditTrail audit)
        {
            _db = db;
            _expenses = expenses;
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
            return entries.OrderByDescending(m => m.ServiceDate).ToPagedResultAsync(query, ToDto);
        }

        public async Task<MaintenanceDto> CreateAsync(CreateMaintenanceRequest r)
        {
            await _db.EnsureActiveAsync<Vehicle>(r.VehicleId);
            if (r.NextServiceDate.HasValue && r.NextServiceDate < r.ServiceDate)
            {
                throw new BadRequestException("Next service date cannot be before the service date.");
            }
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
                entry.VehicleExpense = (await _expenses.StageVehicleExpenseAsync(r.VehicleId, r.Cost)).Expense;
            }
            _db.Add(entry);
            _audit.Record(AuditActions.Create, AuditModules.Maintenance, entry.MaintenanceServiceId, null, new { entry.VehicleId, entry.MaintenanceType, entry.ServiceDate });
            await _db.SaveChangesAsync();
            return await _db.Set<MaintenanceEntry>().AsNoTracking().Where(m => m.MaintenanceServiceId == entry.MaintenanceServiceId).Select(ToDto).FirstAsync();
        }
    }
}

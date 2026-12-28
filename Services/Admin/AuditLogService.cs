using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Admin
{
    public interface IAuditLogService
    {
        Task<PagedResult<AuditLogDto>> GetAsync(AuditLogListQuery query);
    }

    public sealed class AuditLogService : IAuditLogService
    {
        private readonly AppDbContext _db;

        public AuditLogService(AppDbContext db) => _db = db;

        public Task<PagedResult<AuditLogDto>> GetAsync(AuditLogListQuery query)
        {
            var logs = _db.Set<AuditLog>().AsNoTracking();
            if (query.ModuleCode != null) logs = logs.Where(l => l.AuditModuleCode == query.ModuleCode);
            if (query.ActionCode != null) logs = logs.Where(l => l.AuditActionCode == query.ActionCode);
            if (query.From is { } from)
            {
                var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                logs = logs.Where(l => l.OccurredAt >= start);
            }
            if (query.To is { } to)
            {
                var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                logs = logs.Where(l => l.OccurredAt < end);
            }
            if (query.SearchPattern is { } p)
            {
                logs = logs.Where(l => EF.Functions.ILike(l.Actor!.FullName, p) || EF.Functions.ILike(AppDbContext.JsonText(l.NewValue), p) || EF.Functions.ILike(AppDbContext.JsonText(l.OldValue), p));
            }

            return logs.OrderByDescending(l => l.OccurredAt)
                .Select(l => new AuditLogDto(l.AuditLogId, l.OccurredAt, l.Actor != null ? l.Actor.FullName : null,
                    l.AuditActionCode, l.AuditModuleCode, l.RecordId, l.OldValue, l.NewValue))
                .ToPagedResultAsync(query);
        }
    }
}

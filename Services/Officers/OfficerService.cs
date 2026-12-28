using System.Linq.Expressions;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Officers
{
    public interface IOfficerService
    {
        Task<PagedResult<OfficerDto>> GetAllAsync(ListQuery query);
        Task<OfficerDto?> GetByIdAsync(Guid id);
        Task<OfficerDto> CreateAsync(OfficerInput request);
        Task<OfficerDto> UpdateAsync(Guid id, OfficerInput request);
        Task ArchiveAsync(Guid id);
    }

    /// <summary>Officer master data. Archiving hides the officer; their payment history stays.</summary>
    public sealed class OfficerService : IOfficerService
    {
        private static readonly Expression<Func<Officer, OfficerDto>> ToDto = o => new OfficerDto(
            o.OfficerId, o.FullName, o.Designation, o.Department, o.Phone, o.Notes,
            o.Payments.Where(p => p.Transaction.CancelledAt == null).Sum(p => (decimal?)p.Transaction.Amount) ?? 0,
            o.Payments.Count(p => p.Transaction.CancelledAt == null),
            o.CreatedAt);

        private readonly AppDbContext _db;
        private readonly IAuditTrail _audit;
        private readonly IRecordLifecycle _lifecycle;

        public OfficerService(AppDbContext db, IAuditTrail audit, IRecordLifecycle lifecycle)
        {
            _db = db;
            _audit = audit;
            _lifecycle = lifecycle;
        }

        public Task<PagedResult<OfficerDto>> GetAllAsync(ListQuery query)
        {
            var officers = _db.Set<Officer>().AsNoTracking().Active();
            if (query.SearchPattern is { } p)
            {
                officers = officers.Where(o => EF.Functions.ILike(o.FullName, p) || EF.Functions.ILike(o.Department!, p)
                    || EF.Functions.ILike(o.Designation!, p) || EF.Functions.ILike(o.Phone!, p));
            }
            return officers.OrderBy(o => o.FullName).ToPagedResultAsync(query, ToDto);
        }

        public Task<OfficerDto?> GetByIdAsync(Guid id) =>
            _db.Set<Officer>().AsNoTracking().Active().Where(o => o.OfficerId == id).Select(ToDto).FirstOrDefaultAsync();

        public async Task<OfficerDto> CreateAsync(OfficerInput r)
        {
            var officer = new Officer();
            await ApplyAsync(officer, r);
            _db.Add(officer);
            _audit.Record(AuditActions.Create, AuditModules.Officer, officer.OfficerId, null, new { officer.FullName, officer.Department });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(officer.OfficerId))!;
        }

        public async Task<OfficerDto> UpdateAsync(Guid id, OfficerInput r)
        {
            var officer = await _db.FindActiveAsync<Officer>(id);
            var before = new { officer.FullName, officer.Department };
            await ApplyAsync(officer, r);
            _audit.Record(AuditActions.Update, AuditModules.Officer, id, before, new { officer.FullName, officer.Department });
            await _db.SaveChangesAsync();
            return (await GetByIdAsync(id))!;
        }

        public Task ArchiveAsync(Guid id) =>
            _lifecycle.ArchiveAsync<Officer>(id, AuditModules.Officer, o => new { o.FullName });

        /// <summary>Applies the input after checking the candidate key (name within department) among live officers.</summary>
        private async Task ApplyAsync(Officer o, OfficerInput r)
        {
            var name = r.FullName.Trim();
            var department = r.Department.TrimOrNull();
            var duplicate = await _db.Set<Officer>().Active().AnyAsync(x => x.OfficerId != o.OfficerId
                && x.FullName.ToLower() == name.ToLower()
                && (x.Department ?? string.Empty).ToLower() == (department ?? string.Empty).ToLower());
            if (duplicate)
            {
                throw new ConflictException(department == null
                    ? $"An officer named '{name}' already exists."
                    : $"An officer named '{name}' already exists in {department}.");
            }
            o.FullName = name;
            o.Designation = r.Designation.TrimOrNull();
            o.Department = department;
            o.Phone = r.Phone.TrimOrNull();
            o.Notes = r.Notes.TrimOrNull();
        }
    }
}

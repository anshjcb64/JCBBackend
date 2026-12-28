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
    public interface IVehicleDocumentService
    {
        Task<PagedResult<VehicleDocumentDto>> GetAllAsync(VehicleDocumentListQuery query);
        Task<VehicleDocumentDto> CreateAsync(CreateVehicleDocumentRequest request);
    }

    public sealed class VehicleDocumentService : IVehicleDocumentService
    {
        private readonly AppDbContext _db;
        private readonly ILookupValidator _lookups;
        private readonly IAppSettingsProvider _settings;
        private readonly IAuditTrail _audit;
        private readonly TimeProvider _clock;

        public VehicleDocumentService(AppDbContext db, ILookupValidator lookups, IAppSettingsProvider settings, IAuditTrail audit, TimeProvider clock)
        {
            _db = db;
            _lookups = lookups;
            _settings = settings;
            _audit = audit;
            _clock = clock;
        }

        public async Task<PagedResult<VehicleDocumentDto>> GetAllAsync(VehicleDocumentListQuery query)
        {
            var today = _clock.Today();
            var warningCutoff = await WarningCutoffAsync();
            var docs = _db.Set<VehicleDocument>().AsNoTracking().Where(d => d.Vehicle!.DeletedAt == null);
            if (query.VehicleId.HasValue) docs = docs.Where(d => d.VehicleId == query.VehicleId);
            if (query.ExpiringWithinDays is { } days)
            {
                var cutoff = today.AddDays(days);
                docs = docs.Where(d => d.ExpiryDate != null && d.ExpiryDate <= cutoff);
            }
            if (query.SearchPattern is { } p)
            {
                docs = docs.Where(d => EF.Functions.ILike(d.DocumentNumber, p) || EF.Functions.ILike(d.Vehicle!.RegistrationNumber, p));
            }

            return await Project(docs.OrderBy(d => d.ExpiryDate), warningCutoff).ToPagedResultAsync(query);
        }

        private async Task<DateOnly> WarningCutoffAsync() => _clock.Today().AddDays((await _settings.GetAsync()).DocumentExpiryWarningDays);

        private static IQueryable<VehicleDocumentDto> Project(IQueryable<VehicleDocument> docs, DateOnly warningCutoff) =>
            docs.Select(d => new VehicleDocumentDto(d.VehicleDocumentId, d.VehicleId, d.Vehicle!.RegistrationNumber, d.DocumentTypeCode,
                d.DocumentNumber, d.IssueDate, d.ExpiryDate, d.Notes, d.ExpiryDate != null && d.ExpiryDate <= warningCutoff));

        public async Task<VehicleDocumentDto> CreateAsync(CreateVehicleDocumentRequest r)
        {
            await _lookups.RequireAsync(LookupTables.DocumentType, r.DocumentTypeCode, "document type");
            await _db.EnsureActiveAsync<Vehicle>(r.VehicleId);
            if (r.IssueDate.HasValue && r.ExpiryDate.HasValue && r.ExpiryDate < r.IssueDate)
            {
                throw new BadRequestException("Expiry date cannot be before the issue date.");
            }

            var doc = new VehicleDocument
            {
                VehicleId = r.VehicleId,
                DocumentTypeCode = r.DocumentTypeCode,
                DocumentNumber = r.DocumentNumber.Trim(),
                IssueDate = r.IssueDate,
                ExpiryDate = r.ExpiryDate,
                Notes = r.Notes.TrimOrNull()
            };
            _db.Add(doc);
            _audit.Record(AuditActions.Create, AuditModules.VehicleDocument, doc.VehicleDocumentId, null, new { doc.VehicleId, doc.DocumentTypeCode, doc.DocumentNumber, doc.ExpiryDate });
            await _db.SaveChangesAsync();

            return await Project(_db.Set<VehicleDocument>().AsNoTracking().Where(d => d.VehicleDocumentId == doc.VehicleDocumentId), await WarningCutoffAsync()).FirstAsync();
        }
    }
}

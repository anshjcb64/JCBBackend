using AshPro.Api.Constants;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;

namespace AshPro.Api.Services.Common
{
    /// <summary>The two ways a record leaves active use: master data is archived, transactions are cancelled.</summary>
    public interface IRecordLifecycle
    {
        /// <summary>Soft-deletes an active master row and audits <paramref name="snapshot"/> as its last value.</summary>
        Task ArchiveAsync<T>(Guid id, string moduleCode, Func<T, object> snapshot) where T : class, ISoftDeletable;

        /// <summary>Voids a record with a reason; a second cancellation is rejected.</summary>
        Task CancelAsync(ICancellable record, Guid recordId, string moduleCode, string reason);
    }

    public sealed class RecordLifecycle : IRecordLifecycle
    {
        private readonly AppDbContext _db;
        private readonly IUserContext _user;
        private readonly IAuditTrail _audit;
        private readonly TimeProvider _clock;

        public RecordLifecycle(AppDbContext db, IUserContext user, IAuditTrail audit, TimeProvider clock)
        {
            _db = db;
            _user = user;
            _audit = audit;
            _clock = clock;
        }

        public async Task ArchiveAsync<T>(Guid id, string moduleCode, Func<T, object> snapshot) where T : class, ISoftDeletable
        {
            var entity = await _db.FindActiveAsync<T>(id);
            entity.DeletedAt = _clock.UtcNow();
            _audit.Record(AuditActions.Delete, moduleCode, id, snapshot(entity), null);
            await _db.SaveChangesAsync();
        }

        public async Task CancelAsync(ICancellable record, Guid recordId, string moduleCode, string reason)
        {
            if (record.CancelledAt.HasValue)
            {
                throw new ConflictException("This record is already cancelled.");
            }
            record.CancelledAt = _clock.UtcNow();
            record.CancelledBy = _user.UserId;
            record.CancellationReason = reason.Trim();
            _audit.Record(AuditActions.Cancel, moduleCode, recordId, null, new { record.CancellationReason });
            await _db.SaveChangesAsync();
        }
    }
}

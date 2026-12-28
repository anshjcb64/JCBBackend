using System.Text.Json;
using AshPro.Api.Data;
using AshPro.Api.Domain;

namespace AshPro.Api.Infrastructure
{
    /// <summary>Stages audit rows in the current unit of work so they commit atomically with the change.</summary>
    public interface IAuditTrail
    {
        void Record(string actionCode, string moduleCode, Guid? recordId, object? oldValue, object? newValue);
    }

    public sealed class AuditTrail : IAuditTrail
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private readonly AppDbContext _db;
        private readonly IUserContext _user;
        private readonly TimeProvider _clock;

        public AuditTrail(AppDbContext db, IUserContext user, TimeProvider clock)
        {
            _db = db;
            _user = user;
            _clock = clock;
        }

        public void Record(string actionCode, string moduleCode, Guid? recordId, object? oldValue, object? newValue) =>
            _db.Add(new AuditLog
            {
                OccurredAt = _clock.UtcNow(),
                ActorUserId = _user.UserId,
                AuditActionCode = actionCode,
                AuditModuleCode = moduleCode,
                RecordId = recordId,
                OldValue = oldValue == null ? null : JsonSerializer.Serialize(oldValue, Json),
                NewValue = newValue == null ? null : JsonSerializer.Serialize(newValue, Json),
                IpAddress = _user.IpAddress
            });
    }
}

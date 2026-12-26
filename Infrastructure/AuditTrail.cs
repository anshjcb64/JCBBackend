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

        public AuditTrail(AppDbContext db, IUserContext user)
        {
            _db = db;
            _user = user;
        }

        public void Record(string actionCode, string moduleCode, Guid? recordId, object? oldValue, object? newValue) =>
            _db.Add(new AuditLog
            {
                OccurredAt = DateTime.UtcNow,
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

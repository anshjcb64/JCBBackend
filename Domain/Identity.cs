using System.Net;

namespace AshPro.Api.Domain
{
    public class AppUser
    {
        public Guid UserId { get; set; } = Guid.NewGuid();
        public string Email { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string RoleCode { get; set; } = string.Empty;
        public Role? Role { get; set; }
        public string? PasswordHash { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public class OneTimeCode
    {
        public Guid OneTimeCodeId { get; set; } = Guid.NewGuid();
        public Guid UserId { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string CodeHash { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public DateTime? ConsumedAt { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>Append-only audit row; old/new values are JSON documents.</summary>
    public class AuditLog
    {
        public long AuditLogId { get; set; }
        public DateTime OccurredAt { get; set; }
        public Guid? ActorUserId { get; set; }
        public AppUser? Actor { get; set; }
        public string AuditActionCode { get; set; } = string.Empty;
        public string AuditModuleCode { get; set; } = string.Empty;
        public Guid? RecordId { get; set; }
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
        public IPAddress? IpAddress { get; set; }
    }
}

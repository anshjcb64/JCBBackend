using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public class CreateUserRequest
    {
        [Required, MaxLength(120)] public string FullName { get; set; } = string.Empty;
        [Required, EmailAddress, MaxLength(254)] public string Email { get; set; } = string.Empty;
        [MaxLength(16), RegularExpression(Formats.Phone, ErrorMessage = Formats.PhoneMessage)] public string? Phone { get; set; }
        [Required, MinLength(PasswordPolicy.MinLength), MaxLength(PasswordPolicy.MaxLength)] public string Password { get; set; } = string.Empty;
        [Required, MaxLength(40)] public string RoleCode { get; set; } = string.Empty;
    }

    public record UserDto(Guid Id, string FullName, string Email, string? Phone, string RoleCode, bool IsActive, DateTime CreatedAt);

    public class AuditLogListQuery : DateRangeListQuery
    {
        [MaxLength(40)] public string? ModuleCode { get; set; }
        [MaxLength(40)] public string? ActionCode { get; set; }
    }

    public record AuditLogDto(long Id, DateTime OccurredAt, string? ActorName, string ActionCode, string ModuleCode, Guid? RecordId, string? OldValue, string? NewValue);
}

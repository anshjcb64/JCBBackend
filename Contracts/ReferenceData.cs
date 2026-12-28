using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    public record RoleDto(string Code, string Label, string Description, IReadOnlyList<string> Permissions);
    public record PaymentModeDto(string Code, string Label, string SettlementAccount);
    public record TransactionTypeDto(string Code, string Label, string Direction, bool IsExpense);
    public record SiteStatusDto(string Code, string Label, bool IsOpen);
    /// <summary>PayFraction: share of the daily wage earned (1 full day, 0.5 half day, 0 absent).</summary>
    public record AttendanceStatusDto(string Code, string Label, decimal PayFraction);
    public record ExpenseCategoryDto(short Id, string Group, string Name, bool IsActive);

    public record AppSettingsDto(
        string CompanyName, string? Tagline, string? SupportPhone, string? SupportEmail, string? DispatchPhone,
        string? OperationsEmail, string CurrencyCode, string Locale, int DocumentExpiryWarningDays,
        int DefaultReportRangeDays, int OtpExpiryMinutes, int OtpLength);

    /// <summary>Every dropdown, label and threshold the UI needs, read from the database.</summary>
    public record ReferenceDataDto(
        AppSettingsDto Settings,
        IReadOnlyList<RoleDto> Roles,
        IReadOnlyList<PaymentModeDto> PaymentModes,
        IReadOnlyList<TransactionTypeDto> TransactionTypes,
        IReadOnlyList<SiteStatusDto> SiteStatuses,
        IReadOnlyList<AttendanceStatusDto> AttendanceStatuses,
        IReadOnlyList<ExpenseCategoryDto> ExpenseCategories,
        IReadOnlyDictionary<string, IReadOnlyList<LookupDto>> Lookups,
        int MaxPageSize,
        int PasswordMinLength);

    public class UpdateSettingsRequest
    {
        [Required, MaxLength(120)] public string CompanyName { get; set; } = string.Empty;
        [MaxLength(200)] public string? Tagline { get; set; }
        [MaxLength(16), RegularExpression(Formats.Phone, ErrorMessage = Formats.PhoneMessage)] public string? SupportPhone { get; set; }
        [EmailAddress, MaxLength(254)] public string? SupportEmail { get; set; }
        [MaxLength(16), RegularExpression(Formats.Phone, ErrorMessage = Formats.PhoneMessage)] public string? DispatchPhone { get; set; }
        [EmailAddress, MaxLength(254)] public string? OperationsEmail { get; set; }
        [Required, RegularExpression("^[A-Z]{3}$")] public string CurrencyCode { get; set; } = string.Empty;
        [Required, MaxLength(10)] public string Locale { get; set; } = string.Empty;
        [Range(1, 365)] public short DocumentExpiryWarningDays { get; set; }
        [Range(1, 3650)] public short DefaultReportRangeDays { get; set; }
        [Range(1, 60)] public short OtpExpiryMinutes { get; set; }
        [Range(4, 10)] public short OtpLength { get; set; }
    }

    public class CreateExpenseCategoryRequest
    {
        [Required, RegularExpression("^(VEHICLE|GENERAL)$")] public string Group { get; set; } = string.Empty;
        [Required, MaxLength(80)] public string Name { get; set; } = string.Empty;
    }
}

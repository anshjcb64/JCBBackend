namespace AshPro.Api.Domain
{
    /// <summary>Shared shape of the simple lookup tables (mapped once per table as a shared-type entity).</summary>
    public class LookupItem
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public short SortOrder { get; set; }
    }

    public class Role
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public short SortOrder { get; set; }
        public ICollection<RolePermission> Permissions { get; set; } = new List<RolePermission>();
    }

    public class RolePermission
    {
        public string RoleCode { get; set; } = string.Empty;
        public string PermissionCode { get; set; } = string.Empty;
    }

    public class PaymentMode
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string SettlementAccount { get; set; } = string.Empty;
        public short SortOrder { get; set; }
    }

    public class TransactionType
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public bool IsExpense { get; set; }
        public short SortOrder { get; set; }
    }

    public class SiteStatus
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool IsOpen { get; set; }
        public short SortOrder { get; set; }
    }

    public class ExpenseCategory
    {
        public short ExpenseCategoryId { get; set; }
        public string CategoryGroup { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }

    /// <summary>Single-row organisation settings (table <c>app_setting</c>).</summary>
    public class AppSetting
    {
        public bool AppSettingId { get; set; } = true;
        public string CompanyName { get; set; } = string.Empty;
        public string? Tagline { get; set; }
        public string? SupportPhone { get; set; }
        public string? SupportEmail { get; set; }
        public string? DispatchPhone { get; set; }
        public string? OperationsEmail { get; set; }
        public string CurrencyCode { get; set; } = string.Empty;
        public string Locale { get; set; } = string.Empty;
        public short DocumentExpiryWarningDays { get; set; }
        public short DefaultReportRangeDays { get; set; }
        public short OtpExpiryMinutes { get; set; }
        public short OtpLength { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}

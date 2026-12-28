namespace AshPro.Api.Domain
{
    /// <summary>A lookup row identified by its code (the primary key referenced by other tables).</summary>
    public interface ICodedLookup
    {
        string Code { get; }
    }

    /// <summary>Shared shape of the simple lookup tables (mapped once per table as a shared-type entity).</summary>
    public class LookupItem : ICodedLookup
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public short SortOrder { get; set; }
    }

    public class Role : ICodedLookup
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

    public class PaymentMode : ICodedLookup
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string SettlementAccount { get; set; } = string.Empty;
        public short SortOrder { get; set; }
    }

    public class TransactionType : ICodedLookup
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public bool IsExpense { get; set; }
        public short SortOrder { get; set; }
    }

    /// <summary>Full day / half day / absent; <see cref="PayFraction"/> is the share of the daily wage earned.</summary>
    public class AttendanceStatus : ICodedLookup
    {
        public string Code { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public decimal PayFraction { get; set; }
        public short SortOrder { get; set; }
    }

    public class SiteStatus : ICodedLookup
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

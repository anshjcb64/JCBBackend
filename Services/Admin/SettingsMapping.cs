using AshPro.Api.Contracts;
using AshPro.Api.Domain;

namespace AshPro.Api.Services.Admin
{
    /// <summary>How organisation settings are returned to clients (used by reference data and the settings update).</summary>
    public static class SettingsMapping
    {
        public static AppSettingsDto ToDto(this AppSetting s) => new(
            s.CompanyName, s.Tagline, s.SupportPhone, s.SupportEmail, s.DispatchPhone, s.OperationsEmail,
            s.CurrencyCode, s.Locale, s.DocumentExpiryWarningDays, s.DefaultReportRangeDays, s.OtpExpiryMinutes, s.OtpLength);
    }
}

namespace AshPro.Api.Services.Common
{
    /// <summary>Input normalisation shared by every service.</summary>
    public static class StringExtensions
    {
        /// <summary>Trims the value; blank becomes null.</summary>
        public static string? TrimOrNull(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        /// <summary>Canonical form used to store and look up email addresses.</summary>
        public static string NormalizeEmail(this string email) => email.Trim().ToLowerInvariant();
    }
}

using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Options
{
    // Deployment and security configuration only (secrets come from user-secrets or environment variables).
    // Business settings, lists and labels live in the database.

    public sealed class JwtOptions
    {
        public const string SectionName = "Jwt";
        public const int MinimumKeyBytes = 32;

        [Required] public string Key { get; set; } = string.Empty;
        [Required] public string Issuer { get; set; } = string.Empty;
        [Required] public string Audience { get; set; } = string.Empty;
        [Range(5, 1440)] public int ExpiryMinutes { get; set; }
    }

    public static class DatabaseOptions
    {
        public const string PasswordKey = "Database:Password";
        public const string PasswordEnvironmentVariable = "Database__Password";
        public const string SearchPath = "ashpro,extensions,public";
    }

    public sealed class AuthCookieOptions
    {
        public const string SectionName = "AuthCookie";

        [Required] public string Name { get; set; } = string.Empty;
        /// <summary>Lax when UI and API share a site; None (HTTPS only) when they are on different sites.</summary>
        public SameSiteMode SameSite { get; set; } = SameSiteMode.Lax;
        public string? Domain { get; set; }
    }

    public sealed class SmtpOptions
    {
        public const string SectionName = "Smtp";

        public string Host { get; set; } = string.Empty;
        public int Port { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromAddress { get; set; } = string.Empty;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(Host) && Port > 0 && !string.IsNullOrWhiteSpace(Username)
            && !string.IsNullOrWhiteSpace(Password) && !string.IsNullOrWhiteSpace(FromAddress);
    }

    public sealed class CorsOptions
    {
        public const string SectionName = "Cors";
        public string[] AllowedOrigins { get; set; } = [];
    }

    /// <summary>
    /// Enable only when the API is reachable solely through a reverse proxy (Railway, a load balancer).
    /// The API then takes the client IP and scheme from the last X-Forwarded-For / X-Forwarded-Proto hop.
    /// </summary>
    public sealed class ProxyOptions
    {
        public const string SectionName = "Proxy";
        public bool TrustForwardedHeaders { get; set; }
    }

    public sealed class RateLimitingOptions
    {
        public const string SectionName = "RateLimiting";
        [Range(1, 100_000)] public int GlobalPermitsPerMinute { get; set; }
        [Range(1, 1_000)] public int AuthPermitsPerMinute { get; set; }
    }
}

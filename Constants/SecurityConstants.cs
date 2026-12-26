namespace AshPro.Api.Constants
{
    /// <summary>Names shared between authentication, CSRF protection, and rate limiting.</summary>
    public static class SecurityConstants
    {
        /// <summary>
        /// Custom header required on every state-changing request. Browsers cannot send custom headers
        /// cross-origin without a CORS preflight, so this blocks cross-site request forgery against the session cookie.
        /// </summary>
        public const string CsrfHeaderName = "X-Requested-With";
        public const string CsrfHeaderValue = "AshPro";

        public const string CorsPolicy = "AshProCorsPolicy";
        public const string AuthRateLimitPolicy = "auth";

        /// <summary>Authorization policy that only requires a valid session (used by /auth/me and /auth/logout).</summary>
        public const string AuthenticatedPolicy = "Authenticated";

        public const string UserIdClaim = "userId";
        public const string PermissionPolicyPrefix = "permission:";
    }
}

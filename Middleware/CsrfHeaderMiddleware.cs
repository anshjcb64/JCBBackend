using AshPro.Api.Constants;

namespace AshPro.Api.Middleware
{
    /// <summary>
    /// Rejects state-changing requests that lack the custom CSRF header. Because the session lives in a cookie,
    /// a forged cross-site form or fetch would otherwise carry it; custom headers force a CORS preflight,
    /// which only the configured origins pass.
    /// </summary>
    public sealed class CsrfHeaderMiddleware
    {
        private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS", "TRACE" };
        private readonly RequestDelegate _next;

        public CsrfHeaderMiddleware(RequestDelegate next) => _next = next;

        public async Task InvokeAsync(HttpContext context)
        {
            if (!SafeMethods.Contains(context.Request.Method)
                && context.Request.Path.StartsWithSegments("/" + ApiRoutes.Base)
                && !string.Equals(context.Request.Headers[SecurityConstants.CsrfHeaderName], SecurityConstants.CsrfHeaderValue, StringComparison.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    status = StatusCodes.Status403Forbidden,
                    title = "FORBIDDEN",
                    code = "CSRF_HEADER_MISSING",
                    message = $"State-changing requests must include the {SecurityConstants.CsrfHeaderName} header."
                });
                return;
            }

            await _next(context);
        }
    }

    /// <summary>Adds baseline hardening headers to every API response.</summary>
    public sealed class SecurityHeadersMiddleware
    {
        private readonly RequestDelegate _next;

        public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

        public Task InvokeAsync(HttpContext context)
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            headers["Cache-Control"] = "no-store";
            return _next(context);
        }
    }
}

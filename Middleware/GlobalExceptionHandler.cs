using System.Diagnostics;
using AshPro.Api.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AshPro.Api.Middleware
{
    /// <summary>
    /// Converts exceptions into RFC 7807 ProblemDetails. Internal details (SQL, stack traces) are only
    /// included in Development; production responses carry a generic message plus a traceId for log lookup.
    /// </summary>
    public sealed class GlobalExceptionHandler : IExceptionHandler
    {
        private const string UniqueViolationSqlState = "23505";
        private const string ForeignKeyViolationSqlState = "23503";
        private const string CheckViolationSqlState = "23514";
        private const string ExclusionViolationSqlState = "23P01";

        private readonly ILogger<GlobalExceptionHandler> _logger;
        private readonly IHostEnvironment _environment;

        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IHostEnvironment environment)
        {
            _logger = logger;
            _environment = environment;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            var (statusCode, code, detail) = Classify(exception);

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
            }
            else
            {
                _logger.LogWarning("Request failed {StatusCode} ({Code}) on {Method} {Path}: {Message}",
                    statusCode, code, httpContext.Request.Method, httpContext.Request.Path, exception.Message);
            }

            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = code,
                Detail = detail,
                Instance = httpContext.Request.Path
            };
            problem.Extensions["code"] = code;
            problem.Extensions["message"] = detail;
            problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            httpContext.Response.StatusCode = statusCode;
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            return true;
        }

        private (int Status, string Code, string Detail) Classify(Exception exception) => exception switch
        {
            AppException app => (app.StatusCode, app.ErrorCode, app.Message),
            DbUpdateException { InnerException: PostgresException { SqlState: UniqueViolationSqlState } } =>
                (StatusCodes.Status409Conflict, "DUPLICATE_KEY", "A record with the same unique value already exists."),
            DbUpdateException { InnerException: PostgresException { SqlState: ForeignKeyViolationSqlState } } =>
                (StatusCodes.Status409Conflict, "REFERENCE_CONSTRAINT", "The record is referenced by, or references, data that prevents this change."),
            DbUpdateException { InnerException: PostgresException { SqlState: ExclusionViolationSqlState } } =>
                (StatusCodes.Status409Conflict, "OVERLAPPING_PERIOD", "The dates overlap an existing period for the same record."),
            // A named CHECK constraint or domain rejected a value: describe the field instead of echoing PostgreSQL's text.
            DbUpdateException { InnerException: PostgresException { SqlState: CheckViolationSqlState, ConstraintName: { Length: > 0 } name } } =>
                (StatusCodes.Status400BadRequest, "INVALID_VALUE", InvalidValueMessage(name)),
            PostgresException { SqlState: CheckViolationSqlState, ConstraintName: { Length: > 0 } name } =>
                (StatusCodes.Status400BadRequest, "INVALID_VALUE", InvalidValueMessage(name)),
            // Schema triggers raise check violations with user-facing messages (e.g. "no rate in effect").
            DbUpdateException { InnerException: PostgresException { SqlState: CheckViolationSqlState, MessageText: var text } } =>
                (StatusCodes.Status400BadRequest, "BUSINESS_RULE", text),
            PostgresException { SqlState: CheckViolationSqlState, MessageText: var text } =>
                (StatusCodes.Status400BadRequest, "BUSINESS_RULE", text),
            DbUpdateException => (StatusCodes.Status400BadRequest, "DATABASE_CONSTRAINT",
                DevelopmentDetail(exception, "The operation could not be completed due to a data constraint.")),
            BadHttpRequestException bad => (bad.StatusCode, "BAD_REQUEST", "The request was malformed."),
            OperationCanceledException => (StatusCodes.Status499ClientClosedRequest, "REQUEST_CANCELLED", "The request was cancelled."),
            _ => (StatusCodes.Status500InternalServerError, "INTERNAL_ERROR",
                DevelopmentDetail(exception, "An unexpected error occurred. Please try again later."))
        };

        /// <summary>"driver_upi_id_check" → "One of the values is not in the accepted format (driver upi id)."</summary>
        private static string InvalidValueMessage(string constraintName)
        {
            var field = constraintName.EndsWith("_check", StringComparison.Ordinal) ? constraintName[..^"_check".Length] : constraintName;
            return $"One of the values is not in the accepted format ({field.Replace('_', ' ')}).";
        }

        private string DevelopmentDetail(Exception exception, string productionMessage) =>
            _environment.IsDevelopment() ? exception.InnerException?.Message ?? exception.Message : productionMessage;
    }
}

using Microsoft.AspNetCore.Http;

namespace AshPro.Api.Exceptions
{
    /// <summary>Base class for domain exceptions mapped to structured HTTP ProblemDetails.</summary>
    public abstract class AppException : Exception
    {
        public int StatusCode { get; }
        public string ErrorCode { get; }

        protected AppException(string message, int statusCode, string errorCode) : base(message)
        {
            StatusCode = statusCode;
            ErrorCode = errorCode;
        }
    }

    public sealed class NotFoundException : AppException
    {
        public NotFoundException(string entityName, object id)
            : base($"{entityName} with ID '{id}' was not found.", StatusCodes.Status404NotFound, "NOT_FOUND")
        {
        }

        public NotFoundException(string message)
            : base(message, StatusCodes.Status404NotFound, "NOT_FOUND")
        {
        }
    }

    public sealed class BadRequestException : AppException
    {
        public BadRequestException(string message)
            : base(message, StatusCodes.Status400BadRequest, "BAD_REQUEST")
        {
        }
    }

    public sealed class ConflictException : AppException
    {
        public ConflictException(string message)
            : base(message, StatusCodes.Status409Conflict, "CONFLICT")
        {
        }
    }

    public sealed class ForbiddenException : AppException
    {
        public ForbiddenException(string message)
            : base(message, StatusCodes.Status403Forbidden, "FORBIDDEN")
        {
        }
    }

    public sealed class ServiceUnavailableException : AppException
    {
        public ServiceUnavailableException(string message)
            : base(message, StatusCodes.Status503ServiceUnavailable, "SERVICE_UNAVAILABLE")
        {
        }
    }

    public sealed class UnauthorizedException : AppException
    {
        public UnauthorizedException(string message)
            : base(message, StatusCodes.Status401Unauthorized, "UNAUTHORIZED")
        {
        }
    }
}

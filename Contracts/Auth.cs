using System.ComponentModel.DataAnnotations;

namespace AshPro.Api.Contracts
{
    /// <summary>bcrypt only uses the first 72 bytes of a password, so longer input is rejected.</summary>
    public static class PasswordPolicy
    {
        public const int MinLength = 8;
        public const int MaxLength = 72;
    }

    public class LoginRequest
    {
        [Required, EmailAddress, MaxLength(254)]
        public string Email { get; set; } = string.Empty;

        [Required, MaxLength(PasswordPolicy.MaxLength)]
        public string Password { get; set; } = string.Empty;
    }

    public class EmailRequest
    {
        [Required, EmailAddress, MaxLength(254)]
        public string Email { get; set; } = string.Empty;
    }

    public class VerifyOtpRequest : EmailRequest
    {
        [Required, MinLength(4), MaxLength(10)]
        public string Code { get; set; } = string.Empty;
    }

    public class ResetPasswordRequest : VerifyOtpRequest
    {
        [Required, MinLength(PasswordPolicy.MinLength), MaxLength(PasswordPolicy.MaxLength)]
        public string NewPassword { get; set; } = string.Empty;
    }

    /// <summary>Signed-in profile. The session token is only ever sent as an HttpOnly cookie.</summary>
    public record SessionUserDto(Guid Id, string Email, string Name, string RoleCode, string RoleLabel, IReadOnlyList<string> Permissions);

    /// <summary>Public, non-sensitive branding shown on sign-in screens.</summary>
    public record PublicSettingsDto(string CompanyName, string? Tagline, string? SupportPhone, string? SupportEmail, int PasswordMinLength, bool OtpAvailable);

    public record MessageDto(string Message);
}

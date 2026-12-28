using System.Security.Cryptography;
using System.Text;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Data;
using AshPro.Api.Domain;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace AshPro.Api.Services.Auth
{
    public sealed record SessionSignIn(IssuedToken Token, SessionUserDto User);

    public interface IAuthService
    {
        Task<PublicSettingsDto> GetPublicSettingsAsync();
        Task<SessionSignIn?> LoginAsync(LoginRequest request);
        Task SendLoginCodeAsync(string email);
        Task<SessionSignIn?> VerifyLoginCodeAsync(VerifyOtpRequest request);
        Task SendPasswordResetCodeAsync(string email);
        Task<bool> ResetPasswordAsync(ResetPasswordRequest request);
        Task<SessionUserDto?> GetSessionUserAsync(Guid userId);
    }

    /// <summary>
    /// Password and one-time-code sign-in. Codes are SHA-256 hashed, single use, compared in constant time and only
    /// issued to active accounts; responses never reveal whether an email exists.
    /// </summary>
    public sealed class AuthService : IAuthService
    {
        private readonly AppDbContext _db;
        private readonly IEmailSender _email;
        private readonly IJwtTokenIssuer _tokens;
        private readonly IAppSettingsProvider _settings;
        private readonly IPermissionCatalog _permissions;
        private readonly TimeProvider _clock;

        public AuthService(AppDbContext db, IEmailSender email, IJwtTokenIssuer tokens, IAppSettingsProvider settings, IPermissionCatalog permissions,
            TimeProvider clock)
        {
            _clock = clock;
            _db = db;
            _email = email;
            _tokens = tokens;
            _settings = settings;
            _permissions = permissions;
        }

        public async Task<PublicSettingsDto> GetPublicSettingsAsync()
        {
            var s = await _settings.GetAsync();
            return new PublicSettingsDto(s.CompanyName, s.Tagline, s.SupportPhone, s.SupportEmail, PasswordPolicy.MinLength, _email.IsConfigured);
        }

        public async Task<SessionSignIn?> LoginAsync(LoginRequest request)
        {
            var user = await FindActiveUserAsync(request.Email);
            return user != null && PasswordHasher.Verify(request.Password, user.PasswordHash) ? await SignInAsync(user) : null;
        }

        public Task SendLoginCodeAsync(string email) =>
            SendCodeAsync(email, SchemaValues.OtpPurposeLogin, "sign-in");

        public async Task<SessionSignIn?> VerifyLoginCodeAsync(VerifyOtpRequest request)
        {
            var user = await FindActiveUserAsync(request.Email);
            if (user == null || !await ConsumeCodeAsync(user.UserId, SchemaValues.OtpPurposeLogin, request.Code)) return null;
            await _db.SaveChangesAsync();
            return await SignInAsync(user);
        }

        public Task SendPasswordResetCodeAsync(string email) =>
            SendCodeAsync(email, SchemaValues.OtpPurposePasswordReset, "password reset");

        public async Task<bool> ResetPasswordAsync(ResetPasswordRequest request)
        {
            var user = await FindActiveUserAsync(request.Email);
            if (user == null || !await ConsumeCodeAsync(user.UserId, SchemaValues.OtpPurposePasswordReset, request.Code)) return false;

            var tracked = await _db.Set<AppUser>().FirstAsync(u => u.UserId == user.UserId);
            tracked.PasswordHash = PasswordHasher.Hash(request.NewPassword);
            await _db.SaveChangesAsync();
            return true;
        }

        public async Task<SessionUserDto?> GetSessionUserAsync(Guid userId)
        {
            var user = await _db.Set<AppUser>().AsNoTracking().Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.UserId == userId && u.IsActive);
            return user == null ? null : await ToSessionUserAsync(user);
        }

        private async Task<SessionSignIn> SignInAsync(AppUser user)
        {
            var token = _tokens.Issue(user.UserId, user.Email, user.FullName, user.RoleCode);
            return new SessionSignIn(token, await ToSessionUserAsync(user));
        }

        private async Task<SessionUserDto> ToSessionUserAsync(AppUser user)
        {
            var permissions = await _permissions.GetPermissionsAsync(user.RoleCode);
            return new SessionUserDto(user.UserId, user.Email, user.FullName, user.RoleCode, user.Role?.Label ?? user.RoleCode,
                permissions.OrderBy(p => p).ToList());
        }

        private Task<AppUser?> FindActiveUserAsync(string email)
        {
            var normalized = email.NormalizeEmail();
            return _db.Set<AppUser>().AsNoTracking().Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email == normalized && u.IsActive);
        }

        private async Task SendCodeAsync(string email, string purpose, string purposeLabel)
        {
            // Checked before any lookup so the outcome never depends on whether the email exists.
            if (!_email.IsConfigured)
            {
                throw new ServiceUnavailableException("Email delivery is not configured. Use password sign-in or contact your administrator.");
            }

            var user = await FindActiveUserAsync(email);
            if (user == null) return;

            var settings = await _settings.GetAsync();
            var now = _clock.UtcNow();
            await _db.Set<OneTimeCode>()
                .Where(c => c.UserId == user.UserId && c.Purpose == purpose && c.ConsumedAt == null)
                .ExecuteUpdateAsync(c => c.SetProperty(x => x.ConsumedAt, now));

            var code = RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, settings.OtpLength)).ToString().PadLeft(settings.OtpLength, '0');
            _db.Add(new OneTimeCode
            {
                UserId = user.UserId,
                Purpose = purpose,
                CodeHash = Hash(code),
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(settings.OtpExpiryMinutes)
            });
            await _db.SaveChangesAsync();

            await _email.SendAsync(user.Email, $"{settings.CompanyName} {purposeLabel} code",
                $"<p>Your {purposeLabel} code is <strong>{code}</strong>.</p><p>It expires in {settings.OtpExpiryMinutes} minutes. If you did not request it, ignore this email.</p>");
        }

        private async Task<bool> ConsumeCodeAsync(Guid userId, string purpose, string code)
        {
            var now = _clock.UtcNow();
            var stored = await _db.Set<OneTimeCode>()
                .FirstOrDefaultAsync(c => c.UserId == userId && c.Purpose == purpose && c.ConsumedAt == null && c.ExpiresAt > now);
            if (stored == null) return false;

            var matches = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(stored.CodeHash), Encoding.ASCII.GetBytes(Hash(code.Trim())));
            if (matches) stored.ConsumedAt = now;
            return matches;
        }

        private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
    }
}

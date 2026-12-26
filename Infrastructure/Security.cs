using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AshPro.Api.Options;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MimeKit;

namespace AshPro.Api.Infrastructure
{
    /// <summary>bcrypt hashing, compatible with hashes created in SQL by pgcrypto's crypt(…, gen_salt('bf')).</summary>
    public static class PasswordHasher
    {
        private const int WorkFactor = 12;

        public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

        public static bool Verify(string password, string? hash)
        {
            if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(password)) return false;
            try
            {
                return BCrypt.Net.BCrypt.Verify(password, hash);
            }
            catch (BCrypt.Net.SaltParseException)
            {
                return false;
            }
        }
    }

    public sealed record IssuedToken(string Token, DateTimeOffset ExpiresAt);

    public interface IJwtTokenIssuer
    {
        IssuedToken Issue(Guid userId, string email, string name, string roleCode);
    }

    public sealed class JwtTokenIssuer : IJwtTokenIssuer
    {
        private readonly JwtOptions _jwt;

        public JwtTokenIssuer(IOptions<JwtOptions> jwt) => _jwt = jwt.Value;

        public IssuedToken Issue(Guid userId, string email, string name, string roleCode)
        {
            var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_jwt.ExpiryMinutes);
            var descriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                    new Claim(ClaimTypes.Email, email),
                    new Claim(ClaimTypes.Name, name),
                    new Claim(ClaimTypes.Role, roleCode),
                    new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
                ]),
                Expires = expiresAt.UtcDateTime,
                Issuer = _jwt.Issuer,
                Audience = _jwt.Audience,
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key)), SecurityAlgorithms.HmacSha256Signature)
            };
            var handler = new JwtSecurityTokenHandler();
            return new IssuedToken(handler.WriteToken(handler.CreateToken(descriptor)), expiresAt);
        }
    }

    public interface IEmailSender
    {
        bool IsConfigured { get; }
        Task SendAsync(string to, string subject, string htmlBody);
    }

    /// <summary>SMTP delivery via MailKit. Bodies contain one-time codes and are never logged.</summary>
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly SmtpOptions _smtp;
        private readonly IAppSettingsProvider _settings;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IOptions<SmtpOptions> smtp, IAppSettingsProvider settings, ILogger<SmtpEmailSender> logger)
        {
            _smtp = smtp.Value;
            _settings = settings;
            _logger = logger;
        }

        public bool IsConfigured => _smtp.IsConfigured;

        public async Task SendAsync(string to, string subject, string htmlBody)
        {
            // Sender display name is the company name from app_setting, not configuration.
            var settings = await _settings.GetAsync();
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(settings.CompanyName, _smtp.FromAddress));
            message.To.Add(MailboxAddress.Parse(to));
            message.Subject = subject;
            message.Body = new TextPart("html") { Text = htmlBody };

            using var client = new SmtpClient();
            await client.ConnectAsync(_smtp.Host, _smtp.Port, SecureSocketOptions.StartTls);
            await client.AuthenticateAsync(_smtp.Username, _smtp.Password);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
            _logger.LogInformation("Email '{Subject}' sent.", subject);
        }
    }
}

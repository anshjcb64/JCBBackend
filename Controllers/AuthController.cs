using System.Security.Claims;
using AshPro.Api.Constants;
using AshPro.Api.Contracts;
using AshPro.Api.Exceptions;
using AshPro.Api.Infrastructure;
using AshPro.Api.Options;
using AshPro.Api.Services.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace AshPro.Api.Controllers
{
    /// <summary>Session endpoints. Sign-in sets an HttpOnly cookie; the token is never in a response body or URL.</summary>
    [ApiController]
    [Route(ApiRoutes.Auth)]
    [Produces("application/json")]
    [EnableRateLimiting(SecurityConstants.AuthRateLimitPolicy)]
    public class AuthController : ControllerBase
    {
        private const string GenericCodeMessage = "If the email belongs to an active account, a code has been sent.";
        private readonly IAuthService _auth;
        private readonly AuthCookieOptions _cookie;
        private readonly IHostEnvironment _environment;
        private readonly IUserContext _user;

        public AuthController(IAuthService auth, IOptions<AuthCookieOptions> cookie, IHostEnvironment environment, IUserContext user)
        {
            _auth = auth;
            _cookie = cookie.Value;
            _environment = environment;
            _user = user;
        }

        [HttpGet("status"), AllowAnonymous, DisableRateLimiting]
        public async Task<IActionResult> Status() => Ok(await _auth.GetPublicSettingsAsync());

        [HttpPost("login"), AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequest request) =>
            SignIn(await _auth.LoginAsync(request) ?? throw new UnauthorizedException("Invalid email or password."));

        [HttpPost("send-otp"), AllowAnonymous]
        public async Task<IActionResult> SendOtp([FromBody] EmailRequest request)
        {
            await _auth.SendLoginCodeAsync(request.Email);
            return Ok(new MessageDto(GenericCodeMessage));
        }

        [HttpPost("verify-otp"), AllowAnonymous]
        public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest request) =>
            SignIn(await _auth.VerifyLoginCodeAsync(request) ?? throw new UnauthorizedException("Invalid or expired code."));

        [HttpPost("forgot-password"), AllowAnonymous]
        public async Task<IActionResult> ForgotPassword([FromBody] EmailRequest request)
        {
            await _auth.SendPasswordResetCodeAsync(request.Email);
            return Ok(new MessageDto(GenericCodeMessage));
        }

        [HttpPost("reset-password"), AllowAnonymous]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request) =>
            await _auth.ResetPasswordAsync(request)
                ? Ok(new MessageDto("Password has been reset. You can now sign in."))
                : throw new BadRequestException("Invalid or expired code.");

        [HttpGet("me"), Authorize, DisableRateLimiting]
        public async Task<IActionResult> Me()
        {
            var user = _user.UserId is { } id ? await _auth.GetSessionUserAsync(id) : null;
            return user == null ? Unauthorized() : Ok(user);
        }

        [HttpPost("logout"), AllowAnonymous, DisableRateLimiting]
        public IActionResult Logout()
        {
            Response.Cookies.Delete(_cookie.Name, CookieOptions(null));
            return NoContent();
        }

        private IActionResult SignIn(SessionSignIn result)
        {
            Response.Cookies.Append(_cookie.Name, result.Token.Token, CookieOptions(result.Token.ExpiresAt));
            return Ok(result.User);
        }

        private CookieOptions CookieOptions(DateTimeOffset? expires) => new()
        {
            HttpOnly = true,
            Secure = !_environment.IsDevelopment() || _cookie.SameSite == SameSiteMode.None,
            SameSite = _cookie.SameSite,
            Domain = string.IsNullOrWhiteSpace(_cookie.Domain) ? null : _cookie.Domain,
            Path = "/",
            Expires = expires,
            IsEssential = true
        };
    }
}

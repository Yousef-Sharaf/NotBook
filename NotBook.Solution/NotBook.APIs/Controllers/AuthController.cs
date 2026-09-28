using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using NotBook.APIs.Auth;
using NotBook.APIs.Setup;
using NotBook.Application.DTOs.Auth;
using NotBook.Application.Exceptions;
using NotBook.Application.IServices;
using NotBook.Infrastructure.Auth;

namespace NotBook.APIs.Controllers
{
    [Route("api/auth")]
    [ApiController]
    [Produces("application/json")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly IAccountService _accountService;
        private readonly ITokenService _tokenService;
        private readonly RefreshCookie _refreshCookie;
        private readonly IHostEnvironment _environment;
        private readonly GoogleAuthOptions _googleOptions;

        public AuthController(
            IAuthService authService,
            IAccountService accountService,
            ITokenService tokenService,
            RefreshCookie refreshCookie,
            IHostEnvironment environment,
            IOptions<GoogleAuthOptions> googleOptions)
        {
            _authService = authService;
            _accountService = accountService;
            _tokenService = tokenService;
            _refreshCookie = refreshCookie;
            _environment = environment;
            _googleOptions = googleOptions.Value;
        }

        /// <summary>Which sign-in methods this server currently supports.</summary>
        [HttpGet("config")]
        [AllowAnonymous]
        public ActionResult<AuthConfigDto> GetConfig() => new AuthConfigDto
        {
            GoogleClientId = string.IsNullOrWhiteSpace(_googleOptions.ClientId) ? null : _googleOptions.ClientId,
            DevLoginEnabled = _environment.IsDevelopment()
        };

        /// <summary>Create an email+password account. A guest calling this is upgraded in place.</summary>
        [HttpPost("register")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        public async Task<ActionResult<AuthResultDto>> Register(RegisterDto dto) =>
            SignIn(await _authService.RegisterAsync(dto, User.TryGetUserId(), User.IsGuest(), HttpContext.GetClientInfo()));

        [HttpPost("login")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        public async Task<ActionResult<AuthResultDto>> Login(LoginDto dto) =>
            SignIn(await _authService.LoginAsync(dto, HttpContext.GetClientInfo()));

        [HttpPost("guest")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        public async Task<ActionResult<AuthResultDto>> GuestLogin(GuestLoginDto dto) =>
            SignIn(await _authService.GuestLoginAsync(dto, HttpContext.GetClientInfo()));

        /// <summary>Sign in with a Google ID token. A guest calling this is upgraded in place.</summary>
        [HttpPost("google")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        public async Task<ActionResult<AuthResultDto>> GoogleLogin(GoogleLoginDto dto, CancellationToken ct) =>
            SignIn(await _authService.GoogleLoginAsync(dto, User.TryGetUserId(), User.IsGuest(), HttpContext.GetClientInfo(), ct));

        /// <summary>Development only: sign in as a named, pre-confirmed account without a password.</summary>
        [HttpPost("dev-login")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResultDto>> DevLogin(DevLoginDto dto)
        {
            if (!_environment.IsDevelopment())
                return NotFound();

            return SignIn(await _authService.DevLoginAsync(dto, HttpContext.GetClientInfo()));
        }

        /// <summary>Exchange the refresh-token cookie for a new access token (and a rotated cookie).</summary>
        [HttpPost("refresh")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.RefreshPolicy)]
        public async Task<ActionResult<AuthResultDto>> Refresh()
        {
            var raw = _refreshCookie.Read(Request)
                ?? throw new AuthenticationFailedException("You're not signed in.", "refresh_missing");

            try
            {
                return SignIn(await _tokenService.RefreshAsync(raw, HttpContext.GetClientInfo()));
            }
            catch (AuthenticationFailedException ex) when (ex.Code != "refresh_rotated")
            {
                // Dead cookie: clear it so the browser stops sending it. (A just-rotated
                // one is left alone — another tab already holds its replacement.)
                _refreshCookie.Clear(Response);
                throw;
            }
        }

        /// <summary>Sign out this device.</summary>
        [HttpPost("logout")]
        [AllowAnonymous]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> Logout()
        {
            if (_refreshCookie.Read(Request) is { } raw)
                await _tokenService.RevokeAsync(raw);

            _refreshCookie.Clear(Response);
            return NoContent();
        }

        /// <summary>Sign out every device, including already-issued access tokens.</summary>
        [HttpPost("logout-all")]
        [Authorize]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> LogoutAll()
        {
            await _authService.LogoutEverywhereAsync(User.GetUserId());
            _refreshCookie.Clear(Response);
            return NoContent();
        }

        [HttpGet("me")]
        [Authorize]
        public async Task<ActionResult<UserDto>> Me() => await _authService.GetMeAsync(User.GetUserId());

        [HttpPost("confirm-email")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ConfirmEmail(ConfirmEmailDto dto)
        {
            await _accountService.ConfirmEmailAsync(dto);
            return NoContent();
        }

        [HttpPost("resend-confirmation")]
        [Authorize(Policy = Application.Auth.NotBookPolicies.Account)]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        [ProducesResponseType(StatusCodes.Status202Accepted)]
        public async Task<IActionResult> ResendConfirmation()
        {
            await _accountService.ResendEmailConfirmationAsync(User.GetUserId());
            return Accepted();
        }

        /// <summary>Always 202, whether or not the email is registered.</summary>
        [HttpPost("forgot-password")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        [ProducesResponseType(StatusCodes.Status202Accepted)]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordDto dto)
        {
            await _accountService.ForgotPasswordAsync(dto);
            return Accepted();
        }

        /// <summary>Set a new password from an emailed link. Signs out every device.</summary>
        [HttpPost("reset-password")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ResetPassword(ResetPasswordDto dto)
        {
            await _accountService.ResetPasswordAsync(dto);
            _refreshCookie.Clear(Response);
            return NoContent();
        }

        /// <summary>Change password; other devices are signed out, this one gets a fresh session.</summary>
        [HttpPost("change-password")]
        [Authorize(Policy = Application.Auth.NotBookPolicies.Account)]
        [EnableRateLimiting(RateLimitSetup.AuthPolicy)]
        public async Task<ActionResult<AuthResultDto>> ChangePassword(ChangePasswordDto dto) =>
            SignIn(await _accountService.ChangePasswordAsync(User.GetUserId(), dto, HttpContext.GetClientInfo()));

        private AuthResultDto SignIn(AuthSession session)
        {
            _refreshCookie.Write(Response, session.RefreshToken, session.RefreshExpiresAtUtc);
            return session.Result;
        }
    }
}

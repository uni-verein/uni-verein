using System;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Accounts;
using UniVerein.Api.Services.LoginNotification;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using Serilog;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("auth")]
[EnableCors("AllowFrontend")]
public class AuthController : ControllerBase
{
    private const string TwoFactorTokenProvider = "Authenticator";

    private readonly TenantRepository _repo;
    private readonly UserManager<UserEntity> _users;
    private readonly SignInManager<UserEntity> _signIn;
    private readonly UserAccountService _accounts;
    private readonly UniVereinPasswordHasher _hasher;
    private readonly JwtService _jwt;
    private readonly LoginAttemptTracker _loginAttempts;
    private readonly TwoFactorService _twoFactor;
    private readonly AccountLockoutTracker _accountLockout;
    private readonly DeviceTrackingService _devices;
    private readonly LoginNotificationQueue _loginNotifications;
    private readonly TimeProvider _timeProvider;
    private readonly IPublicBaseUrlResolver _baseUrl;

    public AuthController(TenantRepository repo, UserManager<UserEntity> users, SignInManager<UserEntity> signIn,
        UserAccountService accounts, UniVereinPasswordHasher hasher, JwtService jwt, LoginAttemptTracker loginAttempts,
        TwoFactorService twoFactor, AccountLockoutTracker accountLockout, DeviceTrackingService devices,
        LoginNotificationQueue loginNotifications, TimeProvider timeProvider, IPublicBaseUrlResolver baseUrl)
    {
        _repo = repo;
        _users = users;
        _signIn = signIn;
        _accounts = accounts;
        _hasher = hasher;
        _jwt = jwt;
        _loginAttempts = loginAttempts;
        _twoFactor = twoFactor;
        _accountLockout = accountLockout;
        _devices = devices;
        _loginNotifications = loginNotifications;
        _timeProvider = timeProvider;
        _baseUrl = baseUrl;
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    [HttpPost("login")]
    public async Task<ActionResult> LoginAsync([FromBody] LoginRequest request)
    {
        string clientIp = HttpContext.GetClientIpAddress();
        string loginSubject = $"{_repo.CurrentTenantId}|{_users.NormalizeName(request.Username) ?? request.Username}";

        TimeSpan? remaining = _loginAttempts.GetRemainingLockout(loginSubject, clientIp);
        if (remaining.HasValue)
        {
            Log.Warning("AuthController: LoginAsync -> Login blocked by lockout, {RemainingSeconds} seconds remaining.",
                (int)remaining.Value.TotalSeconds);
            return StatusCode((int)HttpStatusCode.Forbidden, new LoginApiBlockedResult()
            {
                Error = $"To many login attempts.",
                RemainingTime = remaining.Value.TotalSeconds
            });
        }

        UserEntity? user = await _users.FindByNameAsync(request.Username);
        if (user == null)
        {
            _hasher.VerifyDummy(request.Password);

            _loginAttempts.RegisterFailure(loginSubject, clientIp);
            Log.Warning("AuthController: Login failed, user not found.");
            return Unauthorized();
        }

        bool legacyHash = UniVereinPasswordHasher.IsLegacyFormat(user.PasswordHash);
        try
        {
            Microsoft.AspNetCore.Identity.SignInResult passwordCheck = await _signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: false);
            if (!passwordCheck.Succeeded)
            {
                _loginAttempts.RegisterFailure(loginSubject, clientIp);
                Log.Warning("AuthController: LoginAsync -> Wrong password for user {UserId}.", user.Id);
                return Unauthorized();
            }
        }
        catch (PasswordHashingBusyException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warning("AuthController: LoginAsync -> Password validation for user {UserId} threw {ExceptionType}.",
                user.Id, ex.GetType().Name);
            return Unauthorized();
        }

        if (legacyHash)
            user = await ReloadIfRehashWasNotSavedAsync(user);

        _loginAttempts.Reset(loginSubject, clientIp);
        user.FailedAttempts = 0;
        user.LastFailedLoginAttempt = null;
        user.BlockingLoginTimeout = null;

        _repo.Update(user);
        await _repo.SaveChangesAsync();

        await NotifyIfNewDeviceAsync(user, clientIp);

        if (user.TotpEnabled)
        {
            Log.Information("AuthController: LoginAsync -> User {UserId} passed the password check, two-factor code required.", user.Id);
            return Ok(new LoginTwoFactorRequiredApiResult { Challenge = _twoFactor.CreateChallenge(user) });
        }

        return await CompleteLoginAsync(user);
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    [HttpPost("login/2fa")]
    public async Task<IActionResult> LoginTwoFactorAsync([FromBody] TwoFactorLoginRequest request)
    {
        string clientIp = HttpContext.GetClientIpAddress();

        (Guid UserId, string StampDigest)? challenge = _twoFactor.ValidateChallenge(request.Challenge);
        UserEntity? user = challenge.HasValue
            ? await _users.FindByIdAsync(challenge.Value.UserId.ToString())
            : null;

        if (user == null || TwoFactorService.StampDigest(user.SecurityStamp) != challenge!.Value.StampDigest ||
            !user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecret))
        {
            Log.Warning("AuthController: LoginTwoFactorAsync -> Invalid or expired challenge.");
            return Unauthorized();
        }

        string trackerSubject = user.Id.ToString();
        bool isCodeGuess = TwoFactorService.IsTotpFormat(request.Code);
        TimeSpan? addressLock = _loginAttempts.GetRemainingLockout(trackerSubject, clientIp, LoginAttemptScope.TWO_FACTOR_LOGIN);
        if (addressLock.HasValue)
        {
            TimeSpan? accountLock = isCodeGuess ? _accountLockout.GetRemainingLockout(user.Id) : null;
            return TwoFactorBlocked(accountLock > addressLock ? accountLock.Value : addressLock.Value, recoveryCodeAllowed: false);
        }

        TimeSpan? startedBlock = null;
        TimeSpan? reservationLock = isCodeGuess ? _accountLockout.ReserveAttempt(user.Id, out startedBlock) : null;
        if (reservationLock.HasValue)
            return TwoFactorBlocked(reservationLock.Value, recoveryCodeAllowed: true);

        if (!await _users.VerifyTwoFactorTokenAsync(user, TwoFactorTokenProvider, request.Code ?? string.Empty))
        {
            if (!(await _users.RedeemTwoFactorRecoveryCodeAsync(user, request.Code ?? string.Empty)).Succeeded)
            {
                _loginAttempts.RegisterFailure(trackerSubject, clientIp, LoginAttemptScope.TWO_FACTOR_LOGIN);
                Log.Warning("AuthController: LoginTwoFactorAsync -> Wrong code for user {UserId}.", user.Id);
                if (startedBlock.HasValue)
                    Log.Warning("AuthController: LoginTwoFactorAsync -> Two-factor login of user {UserId} blocked for {BlockSeconds} seconds after repeated wrong codes.",
                        user.Id, (int)startedBlock.Value.TotalSeconds);

                return Unauthorized();
            }

            Log.Information("AuthController: LoginTwoFactorAsync -> User {UserId} used a recovery code.", user.Id);
        }

        _loginAttempts.Reset(trackerSubject, clientIp, LoginAttemptScope.TWO_FACTOR_LOGIN);
        _accountLockout.Reset(user.Id);
        return await CompleteLoginAsync(user);
    }

    private async Task<UserEntity> ReloadIfRehashWasNotSavedAsync(UserEntity user)
    {
        string? stored = await _repo.Query<UserEntity>().Where(x => x.Id == user.Id).Select(x => x.SecurityStamp).FirstOrDefaultAsync();
        if (stored == user.SecurityStamp)
            return user;

        _repo.Detach(user);
        return (await _users.FindByIdAsync(user.Id.ToString()))!;
    }

    private ObjectResult TwoFactorBlocked(TimeSpan remaining, bool recoveryCodeAllowed)
    {
        Log.Warning("AuthController: LoginTwoFactorAsync -> Blocked by lockout, {RemainingSeconds} seconds remaining.",
            (int)remaining.TotalSeconds);
        return StatusCode((int)HttpStatusCode.Forbidden, new LoginApiBlockedResult()
        {
            Error = "To many login attempts.",
            RemainingTime = remaining.TotalSeconds,
            RecoveryCodeAllowed = recoveryCodeAllowed
        });
    }

    private async Task NotifyIfNewDeviceAsync(UserEntity user, string clientIp)
    {
        try
        {
            if (!await _devices.IsNewDeviceAsync(user.Id, HttpContext))
                return;

            string userAgent = Request.Headers.UserAgent.ToString();
            _loginNotifications.Enqueue(new LoginNotificationJob(user.Id, NormalizeIp(clientIp),
                string.IsNullOrWhiteSpace(userAgent) ? null : userAgent[..Math.Min(userAgent.Length, 512)],
                _timeProvider.GetUtcNow(), user.TotpEnabled, _repo.CurrentTenantId, await _baseUrl.ResolveAsync()));
        }
        catch (Exception ex)
        {
            Log.Error("AuthController: NotifyIfNewDeviceAsync -> User {UserId} threw {ExceptionType}.", user.Id, ex.GetType().Name);
        }
    }

    private static string NormalizeIp(string ip)
    {
        return IPAddress.TryParse(ip, out IPAddress? address) && address.IsIPv4MappedToIPv6
            ? address.MapToIPv4().ToString()
            : ip;
    }

    private async Task<ActionResult> CompleteLoginAsync(UserEntity user)
    {
        Log.Information("AuthController: LoginAsync -> User {UserId} logged in with role {Role}.", user.Id, user.Role);
        await _devices.RegisterAsync(user.Id, HttpContext);
        string token = await _jwt.IssueSessionAsync(HttpContext, user);
        await RememberPublicBaseUrlAsync(user);

        return Ok(new LoginApiResult
        {
            Token = token,
        });
    }

    private async Task RememberPublicBaseUrlAsync(UserEntity user)
    {
        if (user.Role != UserRole.ADMIN)
            return;

        try
        {
            WebPageConfigEntity? config = await _repo.Query<WebPageConfigEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);
            if (config == null)
                return;

            string? stored = config.PublicBaseUrl;
            _baseUrl.Remember(config, Request);
            if (config.PublicBaseUrl == stored)
                return;

            _repo.Update(config);
            await _repo.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            Log.Warning("AuthController: RememberPublicBaseUrlAsync -> The public base URL could not be stored ({ExceptionType}).", ex.GetType().Name);
        }
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<AuthSessionApiResult> GetSession()
    {
        return Ok(new AuthSessionApiResult
        {
            Id = HttpContext.GetActorId(),
            Name = User.FindFirst(ClaimTypes.Name)?.Value ?? string.Empty,
            Role = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty
        });
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> LogoutAsync()
    {
        Guid userId = HttpContext.GetActorId();
        if (userId != Guid.Empty)
        {
            UserEntity? user = await _users.FindByIdAsync(userId.ToString());
            if (user != null)
                await _accounts.RevokeSessionsAsync(user);

            Log.Information("AuthController: LogoutAsync -> User {UserId} logged out, all sessions revoked.", userId);
        }

        AuthCookie.Delete(HttpContext);
        return NoContent();
    }
}
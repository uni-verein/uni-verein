using System;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("users")]
[EnableCors("AllowFrontend")]
[DisabledInDemo]
public class TwoFactorController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly TwoFactorService _twoFactor;
    private readonly AuditService _auditService;
    private readonly LoginAttemptTracker _attempts;
    private readonly JwtService _jwt;
    private readonly UserManager<UserEntity> _users;
    private readonly UserAccountService _accounts;

    public TwoFactorController(TenantRepository repo, TwoFactorService twoFactor, AuditService auditService, LoginAttemptTracker attempts,
        JwtService jwt, UserManager<UserEntity> users, UserAccountService accounts)
    {
        _users = users;
        _accounts = accounts;
        _repo = repo;
        _twoFactor = twoFactor;
        _auditService = auditService;
        _attempts = attempts;
        _jwt = jwt;
    }

    [Authorize]
    [HttpPost("account/2fa/setup")]
    public async Task<ActionResult<TwoFactorSetupApiResult>> SetupAsync([FromBody] TwoFactorPasswordRequest request)
    {
        UserEntity? user = await GetCurrentUserAsync();
        if (user == null)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "User not valid."));

        if (user.TotpEnabled)
            return Conflict(new ApiResults.ErrorResults.ConflictResult(errorCode: ApiErrorCodes.CONFLICT_RESOURCE_ALREADY_EXISTS,
                errorMessage: "Two-factor authentication is already enabled.",
                moreInfo: "Disable two-factor authentication before setting it up again."));

        ActionResult? blocked = CheckLockout(LoginAttemptScope.TWO_FACTOR_SETUP, user);
        if (blocked != null)
            return blocked;

        if (!_accounts.VerifyPassword(user, request.Password))
        {
            RegisterFailure(LoginAttemptScope.TWO_FACTOR_SETUP, user);
            Log.Warning("TwoFactorController: SetupAsync -> Wrong password for user {UserId}.", user.Id);
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "Password is incorrect."));
        }

        ResetFailures(LoginAttemptScope.TWO_FACTOR_SETUP, user);

        string secret = TwoFactorService.GenerateSecret();
        await _twoFactor.StoreSecretAsync(user, secret);
        user.TotpLastUsedStep = null;
        await _repo.SaveChangesAsync();

        return Ok(new TwoFactorSetupApiResult
        {
            Secret = secret,
            OtpAuthUri = _twoFactor.BuildOtpAuthUri(user.Username, secret)
        });
    }

    [Authorize]
    [HttpPost("account/2fa/enable")]
    public async Task<ActionResult<TwoFactorEnabledApiResult>> EnableAsync([FromBody] TwoFactorCodeRequest request)
    {
        UserEntity? user = await GetCurrentUserAsync();
        if (user == null)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "User not valid."));

        if (user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecret))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "Start the two-factor setup first."));

        ActionResult? blocked = CheckLockout(LoginAttemptScope.TWO_FACTOR_ENABLE, user);
        if (blocked != null)
            return blocked;

        string secret = (await _twoFactor.ReadSecretAsync(user))!;
        if (!_twoFactor.TryVerifyCode(secret, request.Code, null, out long step))
        {
            RegisterFailure(LoginAttemptScope.TWO_FACTOR_ENABLE, user);
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "The code is incorrect."));
        }

        System.Collections.Generic.List<string> plain = await _twoFactor.ReplaceRecoveryCodesAsync(user);
        user.TotpEnabled = true;
        user.TotpLastUsedStep = step;
        UserOperationResult enabled = await _accounts.RevokeSessionsAsync(user);
        if (!enabled.Succeeded)
            return FailureFor(enabled);

        await _jwt.IssueSessionAsync(HttpContext, user);
        ResetFailures(LoginAttemptScope.TWO_FACTOR_ENABLE, user);

        await _auditService.LogAsync(AuditLogActions.TWO_FACTOR_ENABLE, nameof(UserEntity), new { UserId = user.Id });
        Log.Information("TwoFactorController: EnableAsync -> User {UserId} enabled two-factor authentication.", user.Id);
        return Ok(new TwoFactorEnabledApiResult { RecoveryCodes = plain });
    }

    [Authorize]
    [HttpPost("account/2fa/disable")]
    public async Task<IActionResult> DisableAsync([FromBody] TwoFactorDisableRequest request)
    {
        UserEntity? user = await GetCurrentUserAsync();
        if (user == null)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "User not valid."));

        if (!user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecret))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "Two-factor authentication is not enabled."));

        ActionResult? blocked = CheckLockout(LoginAttemptScope.TWO_FACTOR_DISABLE, user);
        if (blocked != null)
            return blocked;

        bool passwordOk = _accounts.VerifyPassword(user, request.Password);

        bool codeOk = await _users.VerifyTwoFactorTokenAsync(user, IdentityServiceCollectionExtensions.AuthenticatorProvider, request.Code ?? string.Empty)
                      || (await _users.RedeemTwoFactorRecoveryCodeAsync(user, request.Code ?? string.Empty)).Succeeded;
        if (!passwordOk || !codeOk)
        {
            RegisterFailure(LoginAttemptScope.TWO_FACTOR_DISABLE, user);
            Log.Warning("TwoFactorController: DisableAsync -> Wrong password or code for user {UserId}.", user.Id);
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "Password or code is incorrect."));
        }

        UserOperationResult disabled = await _accounts.ResetTwoFactorAsync(user);
        if (!disabled.Succeeded)
            return FailureFor(disabled);

        await _jwt.IssueSessionAsync(HttpContext, user);
        ResetFailures(LoginAttemptScope.TWO_FACTOR_DISABLE, user);

        await _auditService.LogAsync(AuditLogActions.TWO_FACTOR_DISABLE, nameof(UserEntity), new { UserId = user.Id });
        Log.Information("TwoFactorController: DisableAsync -> User {UserId} disabled two-factor authentication.", user.Id);
        return NoContent();
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpDelete("{id}/2fa")]
    public async Task<IActionResult> ResetAsync([FromRoute] Guid id)
    {
        if (id == HttpContext.GetActorId())
            return StatusCode((int)HttpStatusCode.Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                errorMessage: "Use the account settings to disable your own two-factor authentication.",
                moreInfo: "Admins cannot reset their own two-factor authentication here."));

        UserEntity? user = await _repo.Query<UserEntity>().FirstOrDefaultAsync(x => x.Id == id);
        if (user == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "User not found.",
                moreInfo: $"User with ID {id} not found."));

        UserOperationResult reset = await _accounts.ResetTwoFactorAsync(user);
        if (!reset.Succeeded)
            return FailureFor(reset);

        await _auditService.LogAsync(AuditLogActions.TWO_FACTOR_RESET, nameof(UserEntity), new { UserId = user.Id, user.Username });
        Log.Information("TwoFactorController: ResetAsync -> Two-factor authentication of user {UserId} reset by {ActorId}.",
            user.Id, HttpContext.GetActorId());
        return NoContent();
    }

    private BadRequestObjectResult FailureFor(UserOperationResult result)
    {
        Log.Warning("TwoFactorController: The change of the two-factor state was not saved, {Error}.", result.Error);
        return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: result.Message));
    }

    private void RegisterFailure(LoginAttemptScope scope, UserEntity user)
    {
        _attempts.RegisterFailure(user.Id.ToString(), HttpContext.GetClientIpAddress(), scope);
    }

    private void ResetFailures(LoginAttemptScope scope, UserEntity user)
    {
        _attempts.Reset(user.Id.ToString(), HttpContext.GetClientIpAddress(), scope);
    }

    private ActionResult? CheckLockout(LoginAttemptScope scope, UserEntity user)
    {
        TimeSpan? remaining = _attempts.GetRemainingLockout(user.Id.ToString(), HttpContext.GetClientIpAddress(), scope);
        if (!remaining.HasValue)
            return null;

        return StatusCode((int)HttpStatusCode.Forbidden, new LoginApiBlockedResult()
        {
            Error = "To many attempts.",
            RemainingTime = remaining.Value.TotalSeconds
        });
    }

    private async Task<UserEntity?> GetCurrentUserAsync()
    {
        string? claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out Guid id) ? await _repo.Query<UserEntity>().FirstOrDefaultAsync(x => x.Id == id) : null;
    }
}

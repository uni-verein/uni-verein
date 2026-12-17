using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Security;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using Microsoft.AspNetCore.Mvc;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("users")]
[EnableCors("AllowFrontend")]
public class UsersController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly UserManager<UserEntity> _users;
    private readonly UserAccountService _accounts;
    private readonly CryptoService _cryptoService;
    private readonly TimeProvider _timeProvider;
    private readonly AuditService _auditService;
    private readonly JwtService _jwt;

    public UsersController(TenantRepository repo, UserManager<UserEntity> users, UserAccountService accounts, CryptoService cryptoService,
        TimeProvider timeProvider, AuditService auditService, JwtService jwt)
    {
        _repo = repo;
        _users = users;
        _accounts = accounts;
        _cryptoService = cryptoService;
        _timeProvider = timeProvider;
        _auditService = auditService;
        _jwt = jwt;
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpGet]
    public async Task<ActionResult<List<UserResult>>> GetAllAsync()
    {
        List<UserEntity> users = await _repo.Query<UserEntity>().ToListAsync();
        List<UserResult> result = users.Select(ToResult).ToList();

        return Ok(new UserResults()
        {
            Items = result,
            Total = result.Count
        });
    }

    [Authorize]
    [HttpGet("account")]
    public async Task<ActionResult<UserResult>> GetAccountUserAsync()
    {
        string? userIdClaim = HttpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out Guid id))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "User not valid."));

        UserEntity? userEntity = await _users.FindByIdAsync(id.ToString());
        if (userEntity == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "User not found.",
                moreInfo: $"User not found. User with ID: {id} not found."));

        return Ok(ToResult(userEntity));
    }

    [Authorize]
    [HttpPatch("account")]
    public async Task<ActionResult<UserResult>> UpdateAccountUserAsync([FromBody] UserUpdateRequest request)
    {
        string? userIdClaim = HttpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out Guid id))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "User not valid."));

        request.Role = null;
        return await UpdateAsync(id, request);
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpPost]
    public async Task<ActionResult<UserResult>> CreateAsync([FromBody] UserRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Length > UniVereinUserValidator.MaxUserNameLength)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Username length must be greater than 0 or less 51 characters."));
        if (!UniVereinPasswordValidator.IsValid(request.Password))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: UniVereinPasswordValidator.Message));
        if (!string.IsNullOrWhiteSpace(request.Email) && request.Email.Length > UniVereinUserValidator.MaxEmailLength)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Email length must be less 50 characters."));

        (UserOperationResult created, UserEntity? user) = await _accounts.CreateAsync(request.Username, request.Email, request.Password, request.Role);
        if (!created.Succeeded)
            return ErrorFor(created);

        await _auditService.LogAsync(AuditLogActions.CREATE, nameof(UserEntity),
            new { UserId = user!.Id, user.Username, user.Role });
        Log.Information("UsersController: CreateAsync -> User {UserId} created with role {Role} by {ActorId}.",
            user.Id, user.Role, HttpContext.GetActorId());

        UserResult result = ToResult(user);
        result.TwoFactorEnabled = false;
        return Created("", result);
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpPatch("{id}")]
    public async Task<ActionResult<UserResult>> UpdateAsync([FromRoute] Guid id, [FromBody] UserUpdateRequest request)
    {
        UserEntity? user = await _users.FindByIdAsync(id.ToString());
        if (user == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "User not found.",
                moreInfo: $"User with ID {id} not found."));

        List<string> changedFields = new();
        UserRole oldRole = user.Role;

        bool passwordChange = !string.IsNullOrWhiteSpace(request.Password);
        if (passwordChange && IsCurrentUser(id))
        {
            ActionResult? verifyError = await VerifyCurrentPasswordAsync(user, request.CurrentPassword);
            if (verifyError != null)
                return verifyError;
        }

        if (!string.IsNullOrWhiteSpace(request.Username))
        {
            if (request.Username.Length > UniVereinUserValidator.MaxUserNameLength)
                return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                    moreInfo: "Username length must be greater than 0 or less 51 characters."));

            changedFields.Add("username");
        }

        if (request.Email != null)
        {
            if (request.Email.Length > UniVereinUserValidator.MaxEmailLength)
                return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "Email length must be less 51 characters."));

            changedFields.Add("email");
        }

        if (passwordChange)
        {
            if (!UniVereinPasswordValidator.IsValid(request.Password))
                return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: UniVereinPasswordValidator.Message));

            changedFields.Add("password");
        }

        if (request.Role != null && request.Role != user.Role)
            changedFields.Add("role");

        UserOperationResult updated = await _accounts.UpdateAsync(user,
            new UserChange(
                string.IsNullOrWhiteSpace(request.Username) ? null : request.Username,
                request.Email,
                passwordChange ? request.Password : null,
                request.Role),
            HttpContext.GetActorId());
        if (!updated.Succeeded)
            return ErrorFor(updated);

        if (passwordChange && IsCurrentUser(id))
            await _jwt.IssueSessionAsync(HttpContext, user);

        await _auditService.LogAsync(AuditLogActions.UPDATE, nameof(UserEntity),
            new { UserId = user.Id, user.Username, ChangedFields = changedFields, OldRole = oldRole, NewRole = user.Role });
        Log.Information("UsersController: UpdateAsync -> User {UserId} updated by {ActorId}, changed fields: {ChangedFields}, role: {OldRole} -> {NewRole}.",
            user.Id, HttpContext.GetActorId(), string.Join(",", changedFields), oldRole, user.Role);
        return Ok(ToResult(user));
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAsync([FromRoute] Guid id)
    {
        UserEntity? user = await _users.FindByIdAsync(id.ToString());
        if (user == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "User not found.",
                moreInfo: $"User with ID {id} not found."));

        UserOperationResult deleted = await _accounts.DeleteAsync(user, HttpContext.GetActorId());
        if (!deleted.Succeeded)
            return ErrorFor(deleted);

        await _auditService.LogAsync(AuditLogActions.SOFT_DELETE, nameof(UserEntity),
            new { UserId = id, user.Username, user.Role });
        Log.Information("UsersController: DeleteAsync -> User {UserId} deleted by {ActorId}.", id, HttpContext.GetActorId());
        return Ok();
    }

    private UserResult ToResult(UserEntity user)
    {
        return new UserResult()
        {
            Id = user.Id,
            Username = user.Username,
            Email = _cryptoService.Decrypt(user.Email) ?? string.Empty,
            Role = user.Role,
            TwoFactorEnabled = user.TotpEnabled
        };
    }

    private ActionResult ErrorFor(UserOperationResult result)
    {
        return result.Error switch
        {
            UserOperationError.DuplicateUserName => Conflict(new ApiResults.ErrorResults.ConflictResult(
                errorCode: ApiErrorCodes.CONFLICT_RESOURCE_ALREADY_EXISTS,
                errorMessage: "Username already exists.",
                moreInfo: "User with same name already exists. Try a other name.")),
            UserOperationError.DuplicateEmail => Conflict(new ApiResults.ErrorResults.ConflictResult(
                errorCode: ApiErrorCodes.CONFLICT_RESOURCE_ALREADY_EXISTS,
                errorMessage: "Email already exists.",
                moreInfo: "User with same email already exists. Try a other address.")),
            UserOperationError.OwnRoleChange => StatusCode(StatusCodes.Status403Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                errorMessage: "Admins cannot change their own role.",
                moreInfo: "Role changes for your own account are not allowed.")),
            UserOperationError.OwnAccountDeletion => StatusCode(StatusCodes.Status403Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                errorMessage: "Admins cannot delete their own account.",
                moreInfo: "Self-deletion is not allowed for admin accounts.")),
            UserOperationError.LastAdmin => StatusCode(StatusCodes.Status403Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                errorMessage: "The last administrator cannot be removed.",
                moreInfo: result.Message)),
            UserOperationError.InvalidPassword => BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: UniVereinPasswordValidator.Message)),
            _ => BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: result.Message))
        };
    }

    private async Task<ActionResult?> VerifyCurrentPasswordAsync(UserEntity user, string? currentPassword)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();

        if (user.BlockingLoginTimeout.HasValue && user.BlockingLoginTimeout > now)
        {
            Log.Warning("UsersController: VerifyCurrentPasswordAsync -> Password change for user {UserId} blocked by lockout.", user.Id);
            return StatusCode(StatusCodes.Status403Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                errorMessage: "To many failed password attempts.",
                moreInfo: $"Try again in {Math.Ceiling((user.BlockingLoginTimeout.Value - now).TotalSeconds)} seconds."));
        }

        if (!_accounts.VerifyPassword(user, currentPassword))
        {
            user.FailedAttempts = LoginGuard.GetEffectiveFailedAttempts(user.FailedAttempts, user.LastFailedLoginAttempt, now) + 1;
            user.LastFailedLoginAttempt = now;
            user.BlockingLoginTimeout = LoginGuard.GetLockoutReleaseTime(user.FailedAttempts, now);
            await _repo.SaveChangesAsync();
            Log.Warning("UsersController: VerifyCurrentPasswordAsync -> Wrong current password for user {UserId}, failed attempts: {FailedAttempts}, locked: {Locked}.",
                user.Id, user.FailedAttempts, user.BlockingLoginTimeout.HasValue);
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: "Current password is incorrect."));
        }

        user.FailedAttempts = 0;
        user.LastFailedLoginAttempt = null;
        user.BlockingLoginTimeout = null;
        return null;
    }

    private bool IsCurrentUser(Guid userId)
    {
        string? currentUserIdClaim = HttpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(currentUserIdClaim, out Guid currentUserId) && currentUserId == userId;
    }
}

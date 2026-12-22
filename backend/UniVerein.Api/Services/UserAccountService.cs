using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using UniVerein.Api.Security;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.DAL.Identity;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Services;

public class UserAccountService
{
    public const string PlaceholderUserNamePrefix = "invited-";

    private readonly UserManager<UserEntity> _users;
    private readonly UserStore _store;
    private readonly TenantRepository _repo;

    public UserAccountService(UserManager<UserEntity> users, UserStore store, TenantRepository repo)
    {
        _users = users;
        _store = store;
        _repo = repo;
    }

    public async Task<(UserOperationResult Result, UserEntity? User)> CreateAsync(string username, string? email, string password, UserRole role)
    {
        UserEntity user = new() { UserName = username, Role = role };
        IdentityResult created = await ExecuteAsync(async () =>
        {
            if (!string.IsNullOrWhiteSpace(email))
                await _store.SetEmailAsync(user, email, default);

            return await _users.CreateAsync(user, password);
        });

        return created.Succeeded ? (UserOperationResult.Success, user) : (Map(created), null);
    }

    public async Task<(UserOperationResult Result, UserEntity? User, UserInvitationEntity? Invitation)> CreateInvitedAsync(
        string email, UserRole role, DateTimeOffset expiresAt)
    {
        UserEntity user = new() { UserName = PlaceholderUserNamePrefix + Guid.NewGuid().ToString("N"), Role = role };
        UserInvitationEntity? invitation = null;
        IdentityResult created = await ExecuteAsync(async () =>
        {
            await _store.SetEmailAsync(user, email, default);

            IdentityResult result = await _users.CreateAsync(user, GenerateUnusablePassword());
            if (!result.Succeeded)
                return result;

            invitation = new UserInvitationEntity { UserId = user.Id, ExpiresAt = expiresAt };
            _repo.Add(invitation);
            await _repo.SaveChangesAsync();
            return result;
        });

        return created.Succeeded ? (UserOperationResult.Success, user, invitation) : (Map(created), null, null);
    }

    public Task<UserInvitationEntity?> GetInvitationAsync(Guid userId)
    {
        return _repo.Query<UserInvitationEntity>().FirstOrDefaultAsync(x => x.UserId == userId);
    }

    public async Task<UserOperationResult> ReissueInvitationAsync(UserEntity user, UserInvitationEntity invitation,
        DateTimeOffset expiresAt)
    {
        UserOperationResult stamp = Map(await _users.UpdateSecurityStampAsync(user));
        if (!stamp.Succeeded)
            return stamp;

        invitation.ExpiresAt = expiresAt;
        invitation.SentAt = null;
        _repo.Update(invitation);
        await _repo.SaveChangesAsync();
        return UserOperationResult.Success;
    }

    public async Task MarkInvitationSentAsync(UserInvitationEntity invitation, DateTimeOffset sentAt)
    {
        invitation.SentAt = sentAt;
        _repo.Update(invitation);
        await _repo.SaveChangesAsync();
    }

    public async Task<UserOperationResult> CompleteInvitationAsync(UserEntity user, UserInvitationEntity invitation,
        string username, string password)
    {
        UserOperationResult passwordCheck = await ValidatePasswordAsync(user, password);
        if (!passwordCheck.Succeeded)
            return passwordCheck;

        IdentityResult result = await ExecuteAsync(async () =>
        {
            try
            {
                _repo.Remove(invitation);
                await _repo.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                _repo.ClearChangeTracker();
                return IdentityResult.Failed(new IdentityError { Code = "InvitationAlreadyUsed" });
            }

            await _store.SetUserNameAsync(user, username.Trim(), default);
            user.PasswordHash = _users.PasswordHasher.HashPassword(user, password);
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            return await _users.UpdateAsync(user);
        });

        return Map(result);
    }

    public async Task<UserOperationResult> RevokeInvitationAsync(UserEntity user, UserInvitationEntity invitation)
    {
        IdentityResult result = await ExecuteAsync(async () =>
        {
            _repo.Remove(invitation);
            await _repo.SaveChangesAsync();
            return await _users.DeleteAsync(user);
        });

        return Map(result);
    }

    public bool VerifyPassword(UserEntity user, string? password)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(user.PasswordHash))
            return false;

        return _users.PasswordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    public async Task<UserOperationResult> UpdateAsync(UserEntity user, UserChange change, Guid actorId)
    {
        if (change.Password != null)
        {
            UserOperationResult passwordCheck = await ValidatePasswordAsync(user, change.Password);
            if (!passwordCheck.Succeeded)
                return passwordCheck;
        }

        if (change.Role.HasValue && change.Role.Value != user.Role)
        {
            if (user.Role == UserRole.ADMIN && user.Id == actorId)
                return new UserOperationResult(UserOperationError.OWN_ROLE_CHANGE, "Role changes for your own account are not allowed.");

            if (user.Role == UserRole.ADMIN && await IsLastAdminAsync(user) && !await IsInvitationPendingAsync(user))
                return new UserOperationResult(UserOperationError.LAST_ADMIN, "The last administrator cannot lose the role.");
        }

        if (change.UserName != null)
            await _store.SetUserNameAsync(user, change.UserName, default);

        bool emailChanged = false;
        if (change.Email != null)
        {
            string? currentEmail = await _store.GetEmailAsync(user, default);
            emailChanged = !string.Equals(currentEmail?.Trim() ?? string.Empty, change.Email.Trim(), StringComparison.OrdinalIgnoreCase);
            await _store.SetEmailAsync(user, change.Email, default);
        }

        if (change.Role.HasValue)
            user.Role = change.Role.Value;

        UserInvitationEntity? pendingInvitation = change.Password != null || emailChanged ? await GetInvitationAsync(user.Id) : null;

        if (change.Password != null)
        {
            user.PasswordHash = _users.PasswordHasher.HashPassword(user, change.Password);
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            if (pendingInvitation != null)
                _repo.Remove(pendingInvitation);
        }
        else if (pendingInvitation != null && emailChanged)
        {
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            pendingInvitation.SentAt = null;
            _repo.Update(pendingInvitation);
        }

        return Map(await _users.UpdateAsync(user));
    }

    public async Task<UserOperationResult> ValidatePasswordAsync(UserEntity user, string password)
    {
        foreach (IPasswordValidator<UserEntity> validator in _users.PasswordValidators)
        {
            IdentityResult validation = await validator.ValidateAsync(_users, user, password);
            if (!validation.Succeeded)
                return Map(validation);
        }

        return UserOperationResult.Success;
    }

    public async Task<UserOperationResult> DeleteAsync(UserEntity user, Guid actorId)
    {
        if (user.Role == UserRole.ADMIN && user.Id == actorId)
            return new UserOperationResult(UserOperationError.OWN_ACCOUNT_DELETION, "Self-deletion is not allowed for admin accounts.");

        UserInvitationEntity? invitation = await GetInvitationAsync(user.Id);
        if (invitation == null && user.Role == UserRole.ADMIN && await IsLastAdminAsync(user))
            return new UserOperationResult(UserOperationError.LAST_ADMIN, "The last administrator cannot be deleted.");

        if (invitation != null)
            return await RevokeInvitationAsync(user, invitation);

        return Map(await _users.DeleteAsync(user));
    }

    public async Task<UserOperationResult> RevokeSessionsAsync(UserEntity user)
    {
        return Map(await _users.UpdateSecurityStampAsync(user));
    }

    public async Task<UserOperationResult> ResetTwoFactorAsync(UserEntity user)
    {
        user.TotpEnabled = false;
        user.TotpSecret = null;
        user.TotpLastUsedStep = null;
        UserOperationResult result = Map(await _users.UpdateSecurityStampAsync(user));
        if (result.Succeeded)
            await _store.DeleteRecoveryCodesAsync(user, default);

        return result;
    }

    public Task<IList<Claim>> GetClaimsAsync(UserEntity user)
    {
        return _users.GetClaimsAsync(user);
    }

    public Task<UserOperationResult> AddClaimAsync(UserEntity user, Claim claim)
    {
        return ChangeClaimsAsync(user, () => _users.AddClaimAsync(user, claim));
    }

    public Task<UserOperationResult> RemoveClaimAsync(UserEntity user, Claim claim)
    {
        return ChangeClaimsAsync(user, () => _users.RemoveClaimAsync(user, claim));
    }

    public Task<UserOperationResult> ReplaceClaimAsync(UserEntity user, Claim claim, Claim newClaim)
    {
        return ChangeClaimsAsync(user, () => _users.ReplaceClaimAsync(user, claim, newClaim));
    }

    private async Task<UserOperationResult> ChangeClaimsAsync(UserEntity user, Func<Task<IdentityResult>> change)
    {
        IdentityResult result = await ExecuteAsync(async () =>
        {
            IdentityResult changed = await change();
            return changed.Succeeded ? await _users.UpdateSecurityStampAsync(user) : changed;
        });

        return Map(result);
    }

    private async Task<bool> IsLastAdminAsync(UserEntity user)
    {
        IQueryable<UserInvitationEntity> pending = _repo.Query<UserInvitationEntity>();
        return !await _repo.Query<UserEntity>().AnyAsync(x =>
            x.Role == UserRole.ADMIN && x.Id != user.Id && !pending.Any(i => i.UserId == x.Id));
    }

    public async Task<bool> IsInvitationPendingAsync(UserEntity user)
    {
        return await _repo.Query<UserInvitationEntity>().AnyAsync(x => x.UserId == user.Id);
    }

    private static string GenerateUnusablePassword()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)) + "aA1!";
    }

    private async Task<IdentityResult> ExecuteAsync(Func<Task<IdentityResult>> action)
    {
        if (_repo.HasTransaction)
            return await action();

        await using IDbContextTransaction transaction = await _repo.BeginTransactionAsync();
        IdentityResult result = await action();
        if (result.Succeeded)
            await transaction.CommitAsync();

        return result;
    }

    private static UserOperationResult Map(IdentityResult result)
    {
        if (result.Succeeded)
            return UserOperationResult.Success;

        IdentityError error = result.Errors.First();
        UserOperationError mapped = error.Code switch
        {
            "InvalidUserName" => UserOperationError.INVALID_USER_NAME,
            "InvalidEmail" => UserOperationError.INVALID_EMAIL,
            UniVereinPasswordValidator.ErrorCode => UserOperationError.INVALID_PASSWORD,
            "DuplicateUserName" => UserOperationError.DUPLICATE_USER_NAME,
            "DuplicateEmail" => UserOperationError.DUPLICATE_EMAIL,
            _ => UserOperationError.FAILED
        };

        return new UserOperationResult(mapped, error.Description);
    }
}

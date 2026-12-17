using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.DAL.Identity;

public class UserStore :
    IUserPasswordStore<UserEntity>,
    IUserSecurityStampStore<UserEntity>,
    IUserEmailStore<UserEntity>,
    IUserClaimStore<UserEntity>,
    IUserTwoFactorStore<UserEntity>,
    IUserAuthenticatorKeyStore<UserEntity>,
    IUserTwoFactorRecoveryCodeStore<UserEntity>
{
    private readonly AppDbContext _db;
    private readonly IUserDataProtector _protector;

    internal UserStore(AppDbContext db, IUserDataProtector protector)
    {
        _db = db;
        _protector = protector;
    }

    private IQueryable<UserEntity> Users
    {
        get
        {
            Guid tenantId = _db.CurrentTenantId;
            return _db.Users.Where(x => x.TenantId == tenantId);
        }
    }

    private IQueryable<UserClaimEntity> Claims
    {
        get
        {
            Guid tenantId = _db.CurrentTenantId;
            return _db.UserClaims.Where(x => x.TenantId == tenantId);
        }
    }

    public void Dispose()
    {
    }

    public Task<string> GetUserIdAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.Id.ToString());
    }

    public Task<string?> GetUserNameAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.UserName);
    }

    public Task SetUserNameAsync(UserEntity user, string? userName, CancellationToken cancellationToken)
    {
        user.UserName = userName;
        return Task.CompletedTask;
    }

    public Task<string?> GetNormalizedUserNameAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.NormalizedUserName);
    }

    public Task SetNormalizedUserNameAsync(UserEntity user, string? normalizedName, CancellationToken cancellationToken)
    {
        user.NormalizedUserName = normalizedName;
        return Task.CompletedTask;
    }

    public async Task<IdentityResult> CreateAsync(UserEntity user, CancellationToken cancellationToken)
    {
        user.ConcurrencyStamp ??= Guid.NewGuid().ToString("N");
        _db.Users.Add(user);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueViolation.IsCauseOf(ex))
        {
            _db.Entry(user).State = EntityState.Detached;
            return IdentityResult.Failed(new IdentityError { Code = "DuplicateUserName", Description = "The user name or e-mail address is already taken." });
        }

        return IdentityResult.Success;
    }

    public async Task<IdentityResult> UpdateAsync(UserEntity user, CancellationToken cancellationToken)
    {
        user.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        if (_db.Entry(user).State == EntityState.Detached)
            _db.Users.Update(user);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return IdentityResult.Failed(new IdentityError { Code = "ConcurrencyFailure", Description = "The user was changed by someone else." });
        }
        catch (DbUpdateException ex) when (UniqueViolation.IsCauseOf(ex))
        {
            return IdentityResult.Failed(new IdentityError { Code = "DuplicateUserName", Description = "The user name or e-mail address is already taken." });
        }

        return IdentityResult.Success;
    }

    public async Task<IdentityResult> DeleteAsync(UserEntity user, CancellationToken cancellationToken)
    {
        _db.Users.Remove(user);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return IdentityResult.Failed(new IdentityError { Code = "ConcurrencyFailure", Description = "The user was changed by someone else." });
        }

        return IdentityResult.Success;
    }

    public Task<UserEntity?> FindByIdAsync(string userId, CancellationToken cancellationToken)
    {
        return Guid.TryParse(userId, out Guid id)
            ? Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            : Task.FromResult<UserEntity?>(null);
    }

    public Task<UserEntity?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
    {
        return Users.FirstOrDefaultAsync(x => x.NormalizedUserName == normalizedUserName, cancellationToken);
    }

    public Task SetPasswordHashAsync(UserEntity user, string? passwordHash, CancellationToken cancellationToken)
    {
        user.PasswordHash = passwordHash;
        return Task.CompletedTask;
    }

    public Task<string?> GetPasswordHashAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.PasswordHash);
    }

    public Task<bool> HasPasswordAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));
    }

    public Task SetSecurityStampAsync(UserEntity user, string stamp, CancellationToken cancellationToken)
    {
        user.SecurityStamp = stamp;
        return Task.CompletedTask;
    }

    public Task<string?> GetSecurityStampAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.SecurityStamp);
    }

    public Task SetEmailAsync(UserEntity user, string? email, CancellationToken cancellationToken)
    {
        user.Email = string.IsNullOrWhiteSpace(email) ? null : _protector.Protect(email);
        return Task.CompletedTask;
    }

    public Task<string?> GetEmailAsync(UserEntity user, CancellationToken cancellationToken)
    {
        string? email = _protector.Unprotect(user.Email);
        return Task.FromResult(string.IsNullOrWhiteSpace(email) ? null : email);
    }

    public Task<bool> GetEmailConfirmedAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(false);
    }

    public Task SetEmailConfirmedAsync(UserEntity user, bool confirmed, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task<UserEntity?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        return Users.FirstOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail, cancellationToken);
    }

    public Task<string?> GetNormalizedEmailAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.NormalizedEmail);
    }

    public Task SetNormalizedEmailAsync(UserEntity user, string? normalizedEmail, CancellationToken cancellationToken)
    {
        user.NormalizedEmail = normalizedEmail;
        return Task.CompletedTask;
    }

    public async Task<IList<Claim>> GetClaimsAsync(UserEntity user, CancellationToken cancellationToken)
    {
        List<UserClaimEntity> claims = await Claims.Where(x => x.UserId == user.Id).OrderBy(x => x.Id).ToListAsync(cancellationToken);
        return claims.Select(x => x.ToClaim()).ToList();
    }

    public Task AddClaimsAsync(UserEntity user, IEnumerable<Claim> claims, CancellationToken cancellationToken)
    {
        foreach (Claim claim in claims)
        {
            UserClaimEntity entity = new() { UserId = user.Id, TenantId = user.TenantId };
            entity.InitializeFromClaim(claim);
            _db.UserClaims.Add(entity);
        }

        return Task.CompletedTask;
    }

    public async Task ReplaceClaimAsync(UserEntity user, Claim claim, Claim newClaim, CancellationToken cancellationToken)
    {
        string type = claim.Type;
        string value = claim.Value;
        List<UserClaimEntity> matches = await Claims
            .Where(x => x.UserId == user.Id && x.ClaimType == type && x.ClaimValue == value)
            .ToListAsync(cancellationToken);

        foreach (UserClaimEntity match in matches)
            match.InitializeFromClaim(newClaim);
    }

    public async Task RemoveClaimsAsync(UserEntity user, IEnumerable<Claim> claims, CancellationToken cancellationToken)
    {
        foreach (Claim claim in claims)
        {
            string type = claim.Type;
            string value = claim.Value;
            List<UserClaimEntity> matches = await Claims
                .Where(x => x.UserId == user.Id && x.ClaimType == type && x.ClaimValue == value)
                .ToListAsync(cancellationToken);
            _db.UserClaims.RemoveRange(matches);
        }
    }

    public async Task<IList<UserEntity>> GetUsersForClaimAsync(Claim claim, CancellationToken cancellationToken)
    {
        string type = claim.Type;
        string value = claim.Value;
        Guid tenantId = _db.CurrentTenantId;
        return await (from userClaim in Claims
                      join user in _db.Users on userClaim.UserId equals user.Id
                      where userClaim.ClaimType == type && userClaim.ClaimValue == value && user.TenantId == tenantId
                      select user).ToListAsync(cancellationToken);
    }

    public Task SetTwoFactorEnabledAsync(UserEntity user, bool enabled, CancellationToken cancellationToken)
    {
        user.TotpEnabled = enabled;
        return Task.CompletedTask;
    }

    public Task<bool> GetTwoFactorEnabledAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(user.TotpEnabled);
    }

    public Task SetAuthenticatorKeyAsync(UserEntity user, string key, CancellationToken cancellationToken)
    {
        user.TotpSecret = _protector.Protect(key);
        return Task.CompletedTask;
    }

    public Task<string?> GetAuthenticatorKeyAsync(UserEntity user, CancellationToken cancellationToken)
    {
        return Task.FromResult(string.IsNullOrEmpty(user.TotpSecret) ? null : _protector.Unprotect(user.TotpSecret));
    }

    public async Task ReplaceCodesAsync(UserEntity user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        await DeleteRecoveryCodesAsync(user, cancellationToken);
        _db.UserRecoveryCodes.AddRange(recoveryCodes.Select(code => new UserRecoveryCodeEntity
        {
            UserId = user.Id,
            TenantId = user.TenantId,
            CodeHash = _protector.HashRecoveryCode(code)
        }));
    }

    public async Task<bool> RedeemCodeAsync(UserEntity user, string code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
            return false;

        string hash = _protector.HashRecoveryCode(code);
        Guid tenantId = _db.CurrentTenantId;
        DateTimeOffset now = _db.UtcNow;
        int updated = await _db.UserRecoveryCodes
            .Where(x => x.TenantId == tenantId && x.UserId == user.Id && x.CodeHash == hash && x.UsedAt == null && x.DeletedAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(c => c.UsedAt, now), cancellationToken);

        return updated > 0;
    }

    public Task<int> CountCodesAsync(UserEntity user, CancellationToken cancellationToken)
    {
        Guid tenantId = _db.CurrentTenantId;
        return _db.UserRecoveryCodes.CountAsync(
            x => x.TenantId == tenantId && x.UserId == user.Id && x.UsedAt == null && x.DeletedAt == null, cancellationToken);
    }

    public Task DeleteRecoveryCodesAsync(UserEntity user, CancellationToken cancellationToken)
    {
        Guid tenantId = _db.CurrentTenantId;
        return _db.UserRecoveryCodes
            .Where(x => x.TenantId == tenantId && x.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<bool> TryAdvanceTotpStepAsync(UserEntity user, long step, CancellationToken cancellationToken)
    {
        Guid tenantId = _db.CurrentTenantId;
        int updated = await _db.Users
            .Where(x => x.TenantId == tenantId && x.Id == user.Id && (x.TotpLastUsedStep == null || x.TotpLastUsedStep < step))
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.TotpLastUsedStep, step), cancellationToken);

        if (updated > 0)
            user.TotpLastUsedStep = step;

        return updated > 0;
    }
}

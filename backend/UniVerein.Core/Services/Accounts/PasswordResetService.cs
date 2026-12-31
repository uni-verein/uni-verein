using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.Security;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public class PasswordResetService
{
    public const int MaxIdentifierLength = 100;

    private const string ResetPurpose = "ResetPassword";

    private readonly UserManager<UserEntity> _users;
    private readonly TenantRepository _repo;
    private readonly UserAccountService _accounts;
    private readonly IPublicBaseUrlResolver _baseUrl;
    private readonly PasswordResetMailQueue _queue;
    private readonly LoginAttemptTracker _loginAttempts;

    public PasswordResetService(UserManager<UserEntity> users, TenantRepository repo, UserAccountService accounts,
        IPublicBaseUrlResolver baseUrl, PasswordResetMailQueue queue, LoginAttemptTracker loginAttempts)
    {
        _users = users;
        _repo = repo;
        _accounts = accounts;
        _baseUrl = baseUrl;
        _queue = queue;
        _loginAttempts = loginAttempts;
    }

    public async Task<bool> IsAvailableAsync()
    {
        return await GetBaseUrlIfAvailableAsync() != null;
    }

    public async Task RequestAsync(string identifier)
    {
        string? baseUrl = await GetBaseUrlIfAvailableAsync();
        UserEntity? user = baseUrl == null ? null : await FindUserAsync(identifier);
        if (baseUrl == null || user == null || string.IsNullOrWhiteSpace(user.Email))
            return;

        if (await _accounts.IsInvitationPendingAsync(user))
            return;

        string token = await _users.GeneratePasswordResetTokenAsync(user);
        if (_queue.Enqueue(new PasswordResetMailJob(_repo.CurrentTenantId, user.Id, token, baseUrl)))
            Log.Information("PasswordResetService: RequestAsync -> Reset mail for user {UserId} queued.", user.Id);
    }

    public async Task<AccountTokenResult> ResetAsync(Guid userId, string token, string password, string clientIp)
    {
        UserEntity? user = await _users.FindByIdAsync(userId.ToString());
        if (user == null || await _accounts.IsInvitationPendingAsync(user))
            return new AccountTokenResult(AccountTokenOutcome.INVALID_LINK);

        if (!await _users.VerifyUserTokenAsync(user, PasswordResetTokenProvider.ProviderName, ResetPurpose, token))
        {
            Log.Warning("PasswordResetService: ResetAsync -> Invalid or expired reset link for user {UserId}.", user.Id);
            return new AccountTokenResult(AccountTokenOutcome.INVALID_LINK);
        }

        IdentityResult reset = await _users.ResetPasswordAsync(user, token, password);
        if (!reset.Succeeded)
        {
            bool policy = reset.Errors.Any(e => e.Code == UniVereinPasswordValidator.ErrorCode);
            return new AccountTokenResult(policy ? AccountTokenOutcome.INVALID_PASSWORD : AccountTokenOutcome.INVALID_LINK);
        }

        user.FailedAttempts = 0;
        user.LastFailedLoginAttempt = null;
        user.BlockingLoginTimeout = null;
        _repo.Update(user);
        await _repo.SaveChangesAsync();
        _loginAttempts.Reset($"{_repo.CurrentTenantId}|{_users.NormalizeName(user.Username) ?? user.Username}", clientIp);

        Log.Information("PasswordResetService: ResetAsync -> Password of user {UserId} reset, all sessions ended.", user.Id);
        return new AccountTokenResult(AccountTokenOutcome.SUCCESS, user);
    }

    private async Task<string?> GetBaseUrlIfAvailableAsync()
    {
        if (!await _repo.Query<MailSettingsEntity>().AnyAsync(x => x.DeletedAt == null))
            return null;

        return await _baseUrl.ResolveAsync();
    }

    private async Task<UserEntity?> FindUserAsync(string identifier)
    {
        string trimmed = identifier.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxIdentifierLength)
            return null;

        UserEntity? user = await _users.FindByNameAsync(trimmed);
        if (user == null && trimmed.Contains('@'))
            user = await _users.FindByEmailAsync(trimmed);

        return user;
    }
}

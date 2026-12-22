using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Security;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Services.Accounts;

public class UserInvitationService
{
    private readonly UserManager<UserEntity> _users;
    private readonly UserAccountService _accounts;
    private readonly AccountMailSender _mails;
    private readonly IPublicBaseUrlResolver _baseUrl;
    private readonly TenantRepository _repo;
    private readonly CryptoService _crypto;
    private readonly TimeProvider _time;
    private readonly AccountTokenOptions _options;

    public UserInvitationService(UserManager<UserEntity> users, UserAccountService accounts, AccountMailSender mails,
        IPublicBaseUrlResolver baseUrl, TenantRepository repo, CryptoService crypto, TimeProvider time,
        AccountTokenOptions options)
    {
        _users = users;
        _accounts = accounts;
        _mails = mails;
        _baseUrl = baseUrl;
        _repo = repo;
        _crypto = crypto;
        _time = time;
        _options = options;
    }

    public async Task<bool> IsAvailableAsync()
    {
        if (!await _repo.Query<MailSettingsEntity>().AnyAsync(x => x.DeletedAt == null))
            return false;

        return await _baseUrl.ResolveAsync() != null;
    }

    public async Task<InvitationOutcome> InviteAsync(string email, UserRole role, string? baseUrl = null)
    {
        DateTimeOffset expiresAt = _time.GetUtcNow() + _options.InvitationLifetime;
        (UserOperationResult result, UserEntity? user, UserInvitationEntity? invitation) =
            await _accounts.CreateInvitedAsync(email, role, expiresAt);
        if (!result.Succeeded)
            return new InvitationOutcome(result, null, null, false);

        bool sent = await SendAsync(user!, invitation!, email, baseUrl);
        return new InvitationOutcome(UserOperationResult.Success, user, invitation, sent);
    }

    public async Task<bool> SendAsync(UserEntity user, UserInvitationEntity invitation, string email, string? baseUrl = null)
    {
        baseUrl ??= await _baseUrl.ResolveAsync();
        if (baseUrl == null)
        {
            Log.Warning("UserInvitationService: SendAsync -> No public base URL is available, invitation mail of user {UserId} not sent.", user.Id);
            return false;
        }

        string token = await _users.GenerateUserTokenAsync(user, UserInvitationTokenProvider.ProviderName, UserInvitationTokenProvider.Purpose);
        string link = AccountLinkBuilder.Build(baseUrl, AccountLinkBuilder.AcceptInvitationPath, user.Id, token);
        if (!await _mails.SendInvitationAsync(email, link, invitation.ExpiresAt))
            return false;

        await _accounts.MarkInvitationSentAsync(invitation, _time.GetUtcNow());
        return true;
    }

    public async Task<InvitationOutcome?> ResendAsync(UserEntity user)
    {
        UserInvitationEntity? invitation = await _accounts.GetInvitationAsync(user.Id);
        if (invitation == null)
            return null;

        string email = _crypto.Decrypt(user.Email) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email))
            return new InvitationOutcome(new UserOperationResult(UserOperationError.INVALID_EMAIL, "The user has no email address."), user, invitation, false);

        DateTimeOffset expiresAt = _time.GetUtcNow() + _options.InvitationLifetime;
        UserOperationResult reissued = await _accounts.ReissueInvitationAsync(user, invitation, expiresAt);
        if (!reissued.Succeeded)
            return new InvitationOutcome(reissued, user, invitation, false);

        bool sent = await SendAsync(user, invitation, email);
        return new InvitationOutcome(UserOperationResult.Success, user, invitation, sent);
    }

    public async Task<UserOperationResult?> RevokeAsync(UserEntity user)
    {
        UserInvitationEntity? invitation = await _accounts.GetInvitationAsync(user.Id);
        return invitation == null ? null : await _accounts.RevokeInvitationAsync(user, invitation);
    }

    public async Task<AccountTokenResult> AcceptAsync(Guid userId, string token, string username, string password)
    {
        UserEntity? user = await _users.FindByIdAsync(userId.ToString());
        UserInvitationEntity? invitation = user == null ? null : await _accounts.GetInvitationAsync(user.Id);
        if (user == null || invitation == null || invitation.ExpiresAt <= _time.GetUtcNow() ||
            !await _users.VerifyUserTokenAsync(user, UserInvitationTokenProvider.ProviderName, UserInvitationTokenProvider.Purpose, token))
        {
            Log.Warning("UserInvitationService: AcceptAsync -> Invalid, expired or used invitation of user {UserId}.", userId);
            return new AccountTokenResult(AccountTokenOutcome.INVALID_LINK);
        }

        UserOperationResult completed = await _accounts.CompleteInvitationAsync(user, invitation, username, password);
        if (completed.Error == UserOperationError.INVALID_PASSWORD)
            return new AccountTokenResult(AccountTokenOutcome.INVALID_PASSWORD);

        if (completed.Error == UserOperationError.DUPLICATE_USER_NAME)
            return new AccountTokenResult(AccountTokenOutcome.DUPLICATE_USER_NAME);

        if (completed.Error == UserOperationError.INVALID_USER_NAME)
            return new AccountTokenResult(AccountTokenOutcome.INVALID_USER_NAME);

        if (!completed.Succeeded)
            return new AccountTokenResult(AccountTokenOutcome.INVALID_LINK);

        Log.Information("UserInvitationService: AcceptAsync -> Invitation of user {UserId} accepted.", user.Id);
        return new AccountTokenResult(AccountTokenOutcome.SUCCESS, user);
    }
}

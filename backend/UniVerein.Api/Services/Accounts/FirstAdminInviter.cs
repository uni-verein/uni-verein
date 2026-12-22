using System;
using System.Data;
using System.Net.Mail;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Serilog;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Security;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Services.Accounts;

public class FirstAdminInviter : IFirstAdminInviter
{
    private readonly TenantRepository _repo;
    private readonly UserAccountService _accounts;
    private readonly UserInvitationService _invitations;
    private readonly TimeProvider _time;
    private readonly AccountTokenOptions _options;

    public FirstAdminInviter(TenantRepository repo, UserAccountService accounts, UserInvitationService invitations,
        TimeProvider time, AccountTokenOptions options)
    {
        _repo = repo;
        _accounts = accounts;
        _invitations = invitations;
        _time = time;
        _options = options;
    }

    public async Task<FirstAdminInvitationResult> InviteAsync(string email, string publicBaseUrl)
    {
        string? invalid = Validate(email, publicBaseUrl);
        if (invalid != null)
            return new FirstAdminInvitationResult(FirstAdminInvitationStatus.INVALID, Message: invalid);

        UserEntity? user;
        UserInvitationEntity? invitation;
        await using (IDbContextTransaction transaction = await _repo.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            if (await _repo.Query<UserEntity>().IgnoreQueryFilters(QueryFilter.SOFT_DELETE).AnyAsync())
                return new FirstAdminInvitationResult(FirstAdminInvitationStatus.TENANT_ALREADY_HAS_USERS,
                    Message: "The tenant already has users.");

            DateTimeOffset expiresAt = _time.GetUtcNow() + _options.InvitationLifetime;
            UserOperationResult created;
            (created, user, invitation) = await _accounts.CreateInvitedAsync(email.Trim(), UserRole.ADMIN, expiresAt);
            if (!created.Succeeded)
                return new FirstAdminInvitationResult(FirstAdminInvitationStatus.INVALID, Message: created.Message);

            await transaction.CommitAsync();
        }

        bool sent = await _invitations.SendAsync(user!, invitation!, email.Trim(), publicBaseUrl.Trim().TrimEnd('/'));
        Log.Information("FirstAdminInviter: InviteAsync -> First administrator {UserId} of the tenant invited, mail sent: {MailSent}.",
            user!.Id, sent);
        return new FirstAdminInvitationResult(FirstAdminInvitationStatus.INVITED, user.Id, sent, invitation!.ExpiresAt);
    }

    private static string? Validate(string email, string publicBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Trim().Length > UniVereinUserValidator.MaxEmailLength ||
            !MailAddress.TryCreate(email.Trim(), out _))
            return "The email address must be valid and have less than 51 characters.";

        if (!Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
            return "The public base URL must be an absolute http or https address.";

        return null;
    }
}

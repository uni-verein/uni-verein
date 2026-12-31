using System;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public record InvitationOutcome(UserOperationResult Result, UserEntity? User, UserInvitationEntity? Invitation, bool MailSent)
{
    public DateTimeOffset? ExpiresAt => Invitation?.ExpiresAt;
}

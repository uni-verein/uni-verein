using System;

namespace UniVerein.Api.Services.Accounts;

public record FirstAdminInvitationResult(FirstAdminInvitationStatus Status, Guid? UserId = null, bool MailSent = false,
    DateTimeOffset? ExpiresAt = null, string? Message = null)
{
    public bool Succeeded => Status == FirstAdminInvitationStatus.INVITED;
}

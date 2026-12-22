using System;

namespace UniVerein.Api.Services.Accounts;

public class PasswordResetMailJob
{
    public PasswordResetMailJob(Guid tenantId, Guid userId, string token, string baseUrl)
    {
        TenantId = tenantId;
        UserId = userId;
        Token = token;
        BaseUrl = baseUrl;
    }

    public Guid TenantId { get; }
    public Guid UserId { get; }
    public string Token { get; }
    public string BaseUrl { get; }
}

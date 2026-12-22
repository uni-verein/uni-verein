using System;

namespace UniVerein.Api.Services.Accounts;

public static class AccountLinkBuilder
{
    public const string ResetPasswordPath = "/reset-password";
    public const string AcceptInvitationPath = "/accept-invitation";

    public static string Build(string baseUrl, string path, Guid userId, string token)
    {
        return $"{baseUrl.TrimEnd('/')}{path}?user={userId:D}&token={Uri.EscapeDataString(token)}";
    }
}

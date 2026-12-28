using System;

namespace UniVerein.Api.Security;

public static class TokenAudience
{
    public static string For(Guid tenantId)
    {
        return tenantId.ToString("D");
    }
}

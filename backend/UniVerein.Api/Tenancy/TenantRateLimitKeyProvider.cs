using Microsoft.AspNetCore.Http;
using UniVerein.Api.Extensions;

namespace UniVerein.Api.Tenancy;

public class TenantRateLimitKeyProvider : IRateLimitKeyProvider
{
    public string GetPartitionKey(HttpContext context)
    {
        return $"{context.GetTenantResolution()?.TenantId}|{context.GetClientIpAddress()}";
    }
}

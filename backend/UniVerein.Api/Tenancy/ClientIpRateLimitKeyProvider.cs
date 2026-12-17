using Microsoft.AspNetCore.Http;
using UniVerein.Api.Extensions;

namespace UniVerein.Api.Tenancy;

public class ClientIpRateLimitKeyProvider : IRateLimitKeyProvider
{
    public string GetPartitionKey(HttpContext context)
    {
        return context.GetClientIpAddress();
    }
}

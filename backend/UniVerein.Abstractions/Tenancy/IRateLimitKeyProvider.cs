using Microsoft.AspNetCore.Http;

namespace UniVerein.Api.Tenancy;

public interface IRateLimitKeyProvider
{
    string GetPartitionKey(HttpContext context);
}

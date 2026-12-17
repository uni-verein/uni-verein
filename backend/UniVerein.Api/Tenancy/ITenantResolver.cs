using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace UniVerein.Api.Tenancy;

public interface ITenantResolver
{
    Task<TenantResolution?> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default);
}

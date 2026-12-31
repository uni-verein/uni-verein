using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Tenancy;

public class DefaultTenantResolver : ITenantResolver
{
    private static readonly TenantResolution Default = new(TenantEntity.DefaultId, null);

    public Task<TenantResolution?> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<TenantResolution?>(Default);
    }
}

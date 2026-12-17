using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.IntegrationTests.Infrastructure;

public class TestHostTenantResolver : ITenantResolver
{
    private readonly TestTenantHosts _hosts;
    private readonly GlobalRepository _tenants;

    public TestHostTenantResolver(TestTenantHosts hosts, GlobalRepository tenants)
    {
        _hosts = hosts;
        _tenants = tenants;
    }

    public async Task<TenantResolution?> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        string? host = TestTenantHosts.Normalize(context.Request.Host.Host);
        Guid? tenantId = _hosts.Find(host);
        if (tenantId == null)
            return null;

        bool exists = await _tenants.Query<TenantEntity>()
            .AsNoTracking()
            .AnyAsync(t => t.Id == tenantId && t.DeletedAt == null, cancellationToken);
        return exists ? new TenantResolution(tenantId.Value, host) : null;
    }
}

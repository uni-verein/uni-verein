using Microsoft.AspNetCore.Http;
using UniVerein.Api.Tenancy;

namespace UniVerein.SampleHostTests;

public class SampleTenantResolver : ITenantResolver
{
    private readonly SampleTenantDirectory _directory;

    public SampleTenantResolver(SampleTenantDirectory directory)
    {
        _directory = directory;
    }

    public Task<TenantResolution?> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        string host = context.Request.Host.Host;
        Guid? tenantId = _directory.Find(host);
        return Task.FromResult(tenantId == null ? null : new TenantResolution(tenantId.Value, host));
    }
}

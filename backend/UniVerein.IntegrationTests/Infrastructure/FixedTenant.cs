using UniVerein.DAL.Data;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class FixedTenant : ITenantProvider
{
    public FixedTenant(Guid tenantId)
    {
        TenantId = tenantId;
    }

    public Guid TenantId { get; }
}

using System.Collections.Concurrent;

namespace UniVerein.SampleHostTests;

public class SampleTenantDirectory
{
    private readonly ConcurrentDictionary<string, Guid> _tenants = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string host, Guid tenantId)
    {
        _tenants[host] = tenantId;
    }

    public Guid? Find(string host)
    {
        return _tenants.TryGetValue(host, out Guid tenantId) ? tenantId : null;
    }
}

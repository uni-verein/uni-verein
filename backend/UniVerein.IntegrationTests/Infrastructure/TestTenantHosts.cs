using System.Collections.Concurrent;

namespace UniVerein.IntegrationTests.Infrastructure;

public class TestTenantHosts
{
    private readonly ConcurrentDictionary<string, Guid> _tenants = new();

    public static string? Normalize(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return null;

        return host.Trim().TrimEnd('.').ToLowerInvariant();
    }

    public void Add(string host, Guid tenantId)
    {
        _tenants[Normalize(host)!] = tenantId;
    }

    public Guid? Find(string? host)
    {
        string? normalized = Normalize(host);
        return normalized != null && _tenants.TryGetValue(normalized, out Guid tenantId) ? tenantId : null;
    }
}

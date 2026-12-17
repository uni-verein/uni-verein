using System;
using System.Collections.Concurrent;

namespace UniVerein.Api.Tenancy;

public class HubConnectionTenants
{
    private readonly ConcurrentDictionary<string, Guid> _connections = new();

    public void Register(string connectionId, Guid tenantId)
    {
        _connections[connectionId] = tenantId;
    }

    public void Remove(string connectionId)
    {
        _connections.TryRemove(connectionId, out _);
    }

    public bool IsAllowed(string connectionId, Guid tenantId)
    {
        return !_connections.TryGetValue(connectionId, out Guid owner) || owner == tenantId;
    }
}

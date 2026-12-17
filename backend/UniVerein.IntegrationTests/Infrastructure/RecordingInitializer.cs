using System.Data.Common;
using UniVerein.DAL.Data;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class RecordingInitializer : ITenantConnectionInitializer
{
    public List<Guid> Calls { get; } = [];

    public Task InitializeAsync(DbConnection connection, Guid tenantId, CancellationToken cancellationToken = default)
    {
        Calls.Add(tenantId);
        return Task.CompletedTask;
    }
}

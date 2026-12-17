using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace UniVerein.DAL.Data;

public class NoOpTenantConnectionInitializer : ITenantConnectionInitializer
{
    public Task InitializeAsync(DbConnection connection, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}

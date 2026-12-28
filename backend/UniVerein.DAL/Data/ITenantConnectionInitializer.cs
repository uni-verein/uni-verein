using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace UniVerein.DAL.Data;

public interface ITenantConnectionInitializer
{
    Task InitializeAsync(DbConnection connection, Guid tenantId, CancellationToken cancellationToken = default);

    Task ResetAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}

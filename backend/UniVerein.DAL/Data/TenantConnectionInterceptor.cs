using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;
using UniVerein.DAL.Entities;

namespace UniVerein.DAL.Data;

public class TenantConnectionInterceptor : DbConnectionInterceptor
{
    private readonly ITenantConnectionInitializer _initializer;
    private readonly ITenantProvider? _tenant;

    public TenantConnectionInterceptor(ITenantConnectionInitializer initializer, ITenantProvider? tenant = null)
    {
        _initializer = initializer;
        _tenant = tenant;
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        _initializer.InitializeAsync(connection, CurrentTenantId).GetAwaiter().GetResult();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await _initializer.InitializeAsync(connection, CurrentTenantId, cancellationToken);
    }

    private Guid CurrentTenantId => _tenant?.TenantId ?? TenantEntity.DefaultId;
}

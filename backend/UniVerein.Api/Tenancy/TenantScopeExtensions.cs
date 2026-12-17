using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Context;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Tenancy;

public static class TenantScopeExtensions
{
    public static async Task ForEachTenantAsync(
        this IServiceScopeFactory scopeFactory,
        Func<IServiceProvider, Task> action,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Guid> tenantIds;
        using (IServiceScope scope = scopeFactory.CreateScope())
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantEnumerator>().GetTenantIdsAsync(cancellationToken);

        foreach (Guid tenantId in tenantIds)
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().TenantId = tenantId;
            using (LogContext.PushProperty("TenantId", tenantId))
                await action(scope.ServiceProvider);
        }
    }

    public static IServiceScope CreateTenantScope(this IServiceScopeFactory scopeFactory, Guid tenantId)
    {
        IServiceScope scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().TenantId = tenantId;
        return scope;
    }
}

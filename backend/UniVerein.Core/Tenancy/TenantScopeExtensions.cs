using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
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
        CancellationToken cancellationToken = default,
        int maxDegreeOfParallelism = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDegreeOfParallelism, 1);

        IReadOnlyList<Guid> tenantIds;
        using (IServiceScope scope = scopeFactory.CreateScope())
            tenantIds = await scope.ServiceProvider.GetRequiredService<ITenantEnumerator>().GetTenantIdsAsync(cancellationToken);

        ConcurrentQueue<Exception> failures = new();
        ParallelOptions options = new()
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(tenantIds, options, async (tenantId, _) =>
        {
            try
            {
                using IServiceScope scope = scopeFactory.CreateScope();
                scope.ServiceProvider.GetRequiredService<TenantContext>().TenantId = tenantId;
                using (LogContext.PushProperty("TenantId", tenantId))
                    await action(scope.ServiceProvider);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                failures.Enqueue(ex);
            }
        });

        if (failures.Count == 1)
            ExceptionDispatchInfo.Throw(failures.First());
        if (failures.Count > 1)
            throw new AggregateException(failures);
    }

    public static IServiceScope CreateTenantScope(this IServiceScopeFactory scopeFactory, Guid tenantId)
    {
        IServiceScope scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().TenantId = tenantId;
        return scope;
    }
}

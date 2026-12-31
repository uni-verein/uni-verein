using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using UniVerein.Api.Storage;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Receipts;

public static class ReceiptFileOrphanCheck
{
    private const int MaxLoggedFiles = 20;

    public static async Task<ReceiptFileOrphanCheckResult> RunAsync(IServiceScopeFactory scopeFactory, CancellationToken cancellationToken = default)
    {
        HashSet<string> knownKeys = new(StringComparer.Ordinal);
        List<string> missing = [];

        await scopeFactory.ForEachTenantAsync(async services =>
        {
            TenantRepository repo = services.GetRequiredService<TenantRepository>();
            IFileStorage storage = services.GetRequiredService<IFileStorage>();

            var rows = await repo.Query<ReceiptFileEntity>()
                .IgnoreQueryFilters(QueryFilter.SOFT_DELETE)
                .Select(f => new { f.Id, f.TenantId, f.StorageKey, f.DeletedAt })
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                FileKey key = new(row.TenantId, row.Id);
                knownKeys.Add(row.StorageKey ?? storage.GetStorageKey(key));
                if (row.DeletedAt == null && !await storage.ExistsAsync(key, cancellationToken))
                    missing.Add(row.Id.ToString());
            }
        }, cancellationToken);

        List<string> orphans = [];
        using (IServiceScope scope = scopeFactory.CreateScope())
        {
            IFileStorage storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
            await foreach (StoredFile stored in storage.ListAsync(cancellationToken))
            {
                if (!knownKeys.Contains(stored.StorageKey))
                    orphans.Add(stored.StorageKey);
            }
        }

        if (missing.Count == 0 && orphans.Count == 0)
        {
            Log.Information("ReceiptFileOrphanCheck: RunAsync -> All receipt files and database entries match.");
        }
        else
        {
            Log.Warning("ReceiptFileOrphanCheck: RunAsync -> {MissingCount} receipt files are missing in the storage (for example {Missing}), {OrphanCount} files in the storage have no database entry (for example {Orphans}). Nothing was changed.",
                missing.Count, string.Join(", ", missing.Take(MaxLoggedFiles)), orphans.Count, string.Join(", ", orphans.Take(MaxLoggedFiles)));
        }

        return new ReceiptFileOrphanCheckResult(missing, orphans);
    }
}

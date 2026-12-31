using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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

public class ReceiptFileBackfillService
{
    private const int BatchSize = 100;

    private readonly TenantRepository _repo;
    private readonly IFileStorage _storage;

    public ReceiptFileBackfillService(TenantRepository repo, IFileStorage storage)
    {
        _repo = repo;
        _storage = storage;
    }

    public static async Task<int> RunForAllTenantsAsync(IServiceScopeFactory scopeFactory, CancellationToken cancellationToken = default)
    {
        int updated = 0;
        await scopeFactory.ForEachTenantAsync(async services =>
            updated += await services.GetRequiredService<ReceiptFileBackfillService>().RunAsync(cancellationToken),
            cancellationToken);
        return updated;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        int updated = 0;
        int missing = 0;
        Guid lastId = Guid.Empty;

        while (true)
        {
            List<ReceiptFileEntity> batch = await _repo.Query<ReceiptFileEntity>()
                .IgnoreQueryFilters(QueryFilter.SOFT_DELETE)
                .Where(f => f.Sha256 == null && f.Id > lastId)
                .OrderBy(f => f.Id)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
                break;

            lastId = batch[^1].Id;
            foreach (ReceiptFileEntity file in batch)
            {
                FileKey key = new(file.TenantId, file.Id);
                await using Stream? content = await _storage.OpenReadAsync(key, cancellationToken);
                if (content == null)
                {
                    missing++;
                    continue;
                }

                (long size, string sha256) = await MeasureAsync(content, cancellationToken);
                file.SizeBytes = size;
                file.Sha256 = sha256;
                file.StorageKind = _storage.Kind;
                file.StorageKey = _storage.GetStorageKey(key);
                file.UploadedAt = file.CreatedAt;
                updated++;
            }

            await _repo.SaveChangesAsync(cancellationToken);
            _repo.ClearChangeTracker();
        }

        if (updated > 0 || missing > 0)
            Log.Information("ReceiptFileBackfillService: RunAsync -> {Updated} receipt files completed, {Missing} files not found in the storage and left as they are.",
                updated, missing);

        return updated;
    }

    private static async Task<(long Size, string Sha256)> MeasureAsync(Stream content, CancellationToken cancellationToken)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        long size = 0;
        int read;
        while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            size += read;
        }

        return (size, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
}

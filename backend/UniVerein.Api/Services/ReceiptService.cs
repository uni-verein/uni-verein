using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Serilog;
using UniVerein.Api.Storage;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services;

public class ReceiptService
{
    public const long MaxFileSizeBytes = 10L * 1024 * 1024;

    private readonly IFileStorage _storage;
    private readonly ITenantProvider _tenant;
    private readonly TimeProvider _timeProvider;

    public ReceiptService(IFileStorage storage, ITenantProvider tenant, TimeProvider timeProvider)
    {
        _storage = storage;
        _tenant = tenant;
        _timeProvider = timeProvider;
    }

    public async Task<ReceiptFileEntity> SaveFileAsync(ReceiptEntity receipt, IFormFile file, string contentType,
        int position)
    {
        ReceiptFileEntity receiptFile = new()
        {
            Id = Guid.NewGuid(),
            ReceiptId = receipt.Id,
            Receipt = receipt,
            ContentType = contentType,
            Position = position
        };

        await using MemoryStream buffer = new();
        await using (Stream input = file.OpenReadStream())
            await input.CopyToAsync(buffer);

        await StoreAsync(receiptFile, buffer);
        return receiptFile;
    }

    public async Task StoreContentAsync(ReceiptFileEntity receiptFile, byte[] content, DateTimeOffset? uploadedAt = null)
    {
        await using MemoryStream buffer = new(content, 0, content.Length, writable: false, publiclyVisible: true);
        await StoreAsync(receiptFile, buffer, uploadedAt);
    }

    public Task<Stream?> OpenFileAsync(ReceiptFileEntity receiptFile)
    {
        return _storage.OpenReadAsync(KeyOf(receiptFile));
    }

    public async Task DeleteFilesAsync(IEnumerable<ReceiptFileEntity> files)
    {
        foreach (ReceiptFileEntity receiptFile in files)
            await _storage.DeleteAsync(KeyOf(receiptFile));
    }

    public virtual async Task WriteExportZipAsync(Stream output, byte[] csvBytes, List<ReceiptFileEntity> files)
    {
        await using (ZipArchive archive = new(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry csvEntry = archive.CreateEntry("receipts.csv");
            await using (Stream entryStream = csvEntry.Open())
                await entryStream.WriteAsync(csvBytes);

            foreach (ReceiptFileEntity file in files)
            {
                await using Stream? source = await OpenFileAsync(file);
                if (source == null)
                {
                    Log.Warning($"ReceiptService: WriteExportZipAsync -> File {file.Id} missing on disk, skipped.");
                    continue;
                }

                string entryName = $"files/{file.Id}.{GetExtensionFromContentType(file.ContentType)}";
                ZipArchiveEntry entry = archive.CreateEntry(entryName);
                await using Stream entryStream = entry.Open();
                await source.CopyToAsync(entryStream);
            }
        }
    }

    internal static string GetExtensionFromContentType(string contentType)
    {
        if (contentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase))
            return "pdf";

        const string imagePrefix = "image/";
        if (contentType.StartsWith(imagePrefix, StringComparison.OrdinalIgnoreCase))
        {
            string subtype = contentType[imagePrefix.Length..];
            int plusIndex = subtype.IndexOf('+');
            return plusIndex >= 0 ? subtype[..plusIndex] : subtype;
        }

        return "bin";
    }

    private async Task StoreAsync(ReceiptFileEntity receiptFile, MemoryStream buffer, DateTimeOffset? uploadedAt = null)
    {
        FileKey key = new(_tenant.TenantId, receiptFile.Id);
        buffer.Position = 0;
        await _storage.SaveAsync(key, buffer);

        receiptFile.SizeBytes = buffer.Length;
        receiptFile.Sha256 = Convert.ToHexStringLower(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        receiptFile.StorageKind = _storage.Kind;
        receiptFile.StorageKey = _storage.GetStorageKey(key);
        receiptFile.UploadedAt = uploadedAt ?? _timeProvider.GetUtcNow();
    }

    private FileKey KeyOf(ReceiptFileEntity receiptFile)
    {
        return new FileKey(receiptFile.TenantId != Guid.Empty ? receiptFile.TenantId : _tenant.TenantId, receiptFile.Id);
    }
}

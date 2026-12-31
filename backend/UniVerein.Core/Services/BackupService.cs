using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using UniVerein.Api.Backup;
using UniVerein.Api.Persistence;
using UniVerein.Api.Storage;

namespace UniVerein.Api.Services;

public class BackupService
{
    private const string DatabaseEntryName = "database.sql";
    private const string ReceiptsFolder = "receipts";

    private readonly IBackupProvider _provider;
    private readonly ITenantMigrationRunner _migrations;
    private readonly IFileStorage _storage;

    public BackupService(IBackupProvider provider, ITenantMigrationRunner migrations, IFileStorage storage)
    {
        _provider = provider;
        _migrations = migrations;
        _storage = storage;
    }

    public async Task WriteSqlBackupAsync(Stream output)
    {
        await _provider.WriteDatabaseDumpAsync(output);
    }

    public async Task<bool> RestoreBackupAsync(IFormFile file)
    {
        if (file == null || file.Length == 0)
            throw new ArgumentException("Invalid file");

        await using (Stream sql = file.OpenReadStream())
            await _provider.RestoreDatabaseAsync(sql);

        await _migrations.MigrateAfterRestoreAsync();

        return true;
    }

    public async Task WriteFullBackupZipAsync(Stream output)
    {
        await using (ZipArchive archive = new(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry sqlEntry = archive.CreateEntry(DatabaseEntryName);
            await using (Stream entryStream = sqlEntry.Open())
                await _provider.WriteDatabaseDumpAsync(entryStream);

            await foreach (StoredFile stored in _storage.ListAsync())
            {
                await using Stream? source = await _storage.OpenReadByStorageKeyAsync(stored.StorageKey);
                if (source == null)
                    continue;

                ZipArchiveEntry entry = archive.CreateEntry($"{ReceiptsFolder}/{stored.StorageKey}");
                await using Stream entryStream = entry.Open();
                await source.CopyToAsync(entryStream);
            }
        }
    }

    public async Task<bool> RestoreFullBackupAsync(IFormFile zipFile)
    {
        if (zipFile == null || zipFile.Length == 0)
            throw new ArgumentException("Invalid file");

        string tempZipPath = Path.Combine(Path.GetTempPath(), $"restore_full_{Guid.NewGuid()}.zip");
        await using (FileStream fileStream = File.Create(tempZipPath))
        {
            await zipFile.CopyToAsync(fileStream);
        }

        string extractDir = Path.Combine(Path.GetTempPath(), $"restore_full_{Guid.NewGuid()}");
        await ZipFile.ExtractToDirectoryAsync(tempZipPath, extractDir);

        try
        {
            string sqlPath = Path.Combine(extractDir, DatabaseEntryName);
            if (!File.Exists(sqlPath))
                throw new ArgumentException("Zip archive does not contain a database.sql file.");

            await using (FileStream sqlStream = File.OpenRead(sqlPath))
            {
                await _provider.RestoreDatabaseAsync(sqlStream);
            }

            await _migrations.MigrateAfterRestoreAsync();

            string receiptsExtractDir = Path.Combine(extractDir, ReceiptsFolder);
            if (Directory.Exists(receiptsExtractDir))
            {
                await _storage.ClearAsync();

                foreach (string filePath in Directory.GetFiles(receiptsExtractDir, "*", SearchOption.AllDirectories))
                {
                    string storageKey = Path.GetRelativePath(receiptsExtractDir, filePath).Replace('\\', '/');
                    await using FileStream source = File.OpenRead(filePath);
                    await _storage.SaveByStorageKeyAsync(storageKey, source);
                }
            }

            return true;
        }
        finally
        {
            File.Delete(tempZipPath);
            Directory.Delete(extractDir, recursive: true);
        }
    }
}

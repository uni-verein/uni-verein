using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.Api.Backup;
using UniVerein.Api.Services;
using UniVerein.Api.Storage;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class BackupRoundtripTests : IAsyncLifetime
{
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly string _sourceName = $"uv_backup_source_{Guid.NewGuid():N}";
    private readonly string _targetName = $"uv_backup_target_{Guid.NewGuid():N}";
    private readonly string _sourceFiles = Path.Combine(Path.GetTempPath(), $"uv_backup_files_{Guid.NewGuid():N}");
    private readonly string _targetFiles = Path.Combine(Path.GetTempPath(), $"uv_backup_files_{Guid.NewGuid():N}");
    private string _source = string.Empty;
    private string _target = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        foreach (string name in new[] { _sourceName, _targetName })
        {
            await using NpgsqlCommand create = new($"CREATE DATABASE \"{name}\"", server);
            await create.ExecuteNonQueryAsync();
        }

        _source = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _sourceName, Pooling = false }.ToString();
        _target = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _targetName, Pooling = false }.ToString();
    }

    public async Task DisposeAsync()
    {
        foreach (string directory in new[] { _sourceFiles, _targetFiles })
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);

        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        foreach (string name in new[] { _sourceName, _targetName })
        {
            await using NpgsqlCommand drop = new($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)", server);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task FullBackup_RestoredIntoAnEmptyDatabase_ReproducesEveryTableAndReceiptFile()
    {
        // Arrange
        await using (AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_source).Options, TimeProvider.System))
            await db.Database.MigrateAsync();

        await using PostgresApplicationFactory factory = new(_source);
        LocalFileStorage sourceStorage = CreateStorage(_sourceFiles);
        Guid otherTenant = Guid.NewGuid();
        await ExecuteAsync(_source, $"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{otherTenant}', now(), 'Other')");
        await SeedTenantAsync(factory, TenantEntity.DefaultId, sourceStorage);
        await SeedTenantAsync(factory, otherTenant, sourceStorage);
        BackupService source = new(new PgDumpBackupProvider(Configure(_source)), new NoOpMigrationRunner(), sourceStorage);
        BackupService target = new(new PgDumpBackupProvider(Configure(_target)), new NoOpMigrationRunner(), CreateStorage(_targetFiles));
        await using MemoryStream backup = new();

        // Act
        await source.WriteFullBackupZipAsync(backup);
        backup.Position = 0;
        bool restored = await target.RestoreFullBackupAsync(new FormFile(backup, 0, backup.Length, "file", "backup.zip"));

        // Assert
        restored.ShouldBeTrue();
        SortedDictionary<string, string> sourceTables = await FingerprintTablesAsync(_source);
        SortedDictionary<string, string> targetTables = await FingerprintTablesAsync(_target);
        sourceTables.Count.ShouldBeGreaterThan(20);
        sourceTables["Receipts"].ShouldStartWith("2:");
        sourceTables["BookingNumbers"].ShouldStartWith("2:");
        sourceTables["ReceiptFiles"].ShouldStartWith("2:");
        targetTables.ShouldBe(sourceTables);

        SortedDictionary<string, string> sourceFiles = HashFiles(_sourceFiles);
        sourceFiles.Count.ShouldBe(2);
        HashFiles(_targetFiles).ShouldBe(sourceFiles);
    }

    private static IConfiguration Configure(string connection)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connection })
            .Build();
    }

    private static LocalFileStorage CreateStorage(string path)
    {
        return new LocalFileStorage(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RECEIPT_STORAGE_PATH"] = path })
            .Build());
    }

    private static async Task SeedTenantAsync(PostgresApplicationFactory factory, Guid tenantId, LocalFileStorage storage)
    {
        using IServiceScope scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        await scope.ServiceProvider.GetRequiredService<IReferenceDataSeeder>().SeedAsync(repo);

        DateTime date = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        byte[] content = Encoding.UTF8.GetBytes($"receipt of {tenantId}");
        Guid fileId = Guid.NewGuid();
        UserEntity user = new()
        {
            Id = Guid.NewGuid(),
            Username = $"user-{tenantId:N}",
            PasswordHash = "hash",
            SecurityStamp = "stamp",
            Role = UserRole.ADMIN
        };
        IncomeCategoryEntity category = new() { Id = Guid.NewGuid(), Name = "Spenden" };
        IncomeEntity income = new()
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            Payer = "Spender",
            Amount = 10,
            IncomeDate = date,
            Paid = DateTimeOffset.UtcNow,
            PaymentDate = date
        };
        ReceiptEntity receipt = new()
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Amount = 30m,
            ReceiptDate = date,
            PaymentMethod = ReceiptPaymentMethod.CASH
        };
        receipt.Files.Add(new ReceiptFileEntity
        {
            Id = fileId,
            Receipt = receipt,
            ContentType = "image/png",
            SizeBytes = content.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(),
            StorageKind = LocalFileStorage.StorageKind,
            StorageKey = fileId.ToString()
        });
        repo.Add(user);
        repo.Add(category);
        repo.Add(income);
        repo.Add(receipt);
        await repo.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<BookingNumberService>().TryAssignIncomeAsync(income, date);

        await using MemoryStream stream = new(content);
        await storage.SaveByStorageKeyAsync(fileId.ToString(), stream);
    }

    private static async Task ExecuteAsync(string connection, string sql)
    {
        await using NpgsqlConnection npgsql = new(connection);
        await npgsql.OpenAsync();
        await using NpgsqlCommand command = new(sql, npgsql);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<SortedDictionary<string, string>> FingerprintTablesAsync(string connection)
    {
        await using NpgsqlConnection npgsql = new(connection);
        await npgsql.OpenAsync();
        List<string> tables = [];
        await using (NpgsqlCommand list = new("SELECT tablename FROM pg_tables WHERE schemaname = 'public'", npgsql))
        await using (NpgsqlDataReader reader = await list.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                tables.Add(reader.GetString(0));

        SortedDictionary<string, string> fingerprints = new(StringComparer.Ordinal);
        foreach (string table in tables)
        {
            await using NpgsqlCommand command = new(
                $"SELECT count(*) || ':' || coalesce(md5(string_agg(t::text, '|' ORDER BY t::text)), '') FROM public.\"{table}\" t", npgsql);
            fingerprints[table] = (string)(await command.ExecuteScalarAsync())!;
        }

        return fingerprints;
    }

    private static SortedDictionary<string, string> HashFiles(string directory)
    {
        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            hashes[Path.GetRelativePath(directory, file).Replace('\\', '/')] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

        return hashes;
    }
}

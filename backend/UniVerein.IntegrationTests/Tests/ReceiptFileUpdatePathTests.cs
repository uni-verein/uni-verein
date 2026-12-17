using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Receipts;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class ReceiptFileUpdatePathTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261212154348_MultiTenancyHardening";
    private const string Password = "Old-Password-1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _databaseName = $"uv_receipts_{Guid.NewGuid():N}";
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly CryptoService _crypto;
    private string _connection = string.Empty;

    public ReceiptFileUpdatePathTests()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["HMAC_KEY"] = "q1vS3HsULznptaiT2P7UeecvyrXEGBctp07Wnc/Rb70=",
            ["CRYPTO_KEY"] = "q1vS3HsULznptaiT2P7UeecvyrXEGBctp07Wnc/Rb70="
        }).Build();
        _crypto = new CryptoService(configuration);
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        await using NpgsqlCommand create = new($"CREATE DATABASE \"{_databaseName}\"", server);
        await create.ExecuteNonQueryAsync();
        _connection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName, Pooling = false }.ToString();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await using NpgsqlConnection server = new(_serverConnection);
        await server.OpenAsync();
        await using NpgsqlCommand drop = new($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", server);
        await drop.ExecuteNonQueryAsync();
    }

    [PostgresFact]
    public async Task Update_KeepsExistingReceiptFilesReadableAndFillsTheMetadataInTheBackground()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid admin = await InsertUserAsync("Admin");
        Guid receipt = Guid.NewGuid();
        Guid present = Guid.NewGuid();
        Guid missing = Guid.NewGuid();
        await ExecuteAsync($"INSERT INTO \"Receipts\" (id, created_at, tenant_id, user_id, amount, receipt_date) VALUES ('{receipt}', now(), '{TenantEntity.DefaultId}', '{admin}', 12.50, now())");
        await InsertReceiptFileAsync(present, receipt);
        await InsertReceiptFileAsync(missing, receipt);
        byte[] content = Encoding.ASCII.GetBytes("%PDF-1.4 stored by the old version");

        // Act
        Migrate();
        await using PostgresApplicationFactory factory = new(_connection);
        string storagePath = Path.GetFullPath(factory.Services.GetRequiredService<IConfiguration>()["RECEIPT_STORAGE_PATH"]!);
        Directory.CreateDirectory(storagePath);
        string presentPath = Path.Combine(storagePath, present.ToString());
        await File.WriteAllBytesAsync(presentPath, content);

        try
        {
            IServiceScopeFactory scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
            await UserIdentityBackfillService.RunForAllTenantsAsync(scopes);
            HttpClient client = factory.CreateClient();
            HttpResponseMessage login = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = "Admin", Password = Password });
            string token = (await login.Content.ReadFromJsonAsync<LoginApiResult>(Json))!.Token;

            (await CountAsync("SELECT count(*) FROM \"ReceiptFiles\" WHERE sha256 IS NULL AND size_bytes IS NULL AND storage_kind IS NULL AND storage_key IS NULL AND uploaded_at IS NULL")).ShouldBe(2);
            HttpResponseMessage beforeBackfill = await client.WithBearerToken(token).GetAsync($"/receipts/{receipt}/files/{present}");
            int filled = await ReceiptFileBackfillService.RunForAllTenantsAsync(scopes);
            HttpResponseMessage afterBackfill = await client.WithBearerToken(token).GetAsync($"/receipts/{receipt}/files/{present}");
            HttpResponseMessage missingFile = await client.WithBearerToken(token).GetAsync($"/receipts/{receipt}/files/{missing}");

            // Assert
            beforeBackfill.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await beforeBackfill.Content.ReadAsByteArrayAsync()).ShouldBe(content);
            filled.ShouldBe(1);
            afterBackfill.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await afterBackfill.Content.ReadAsByteArrayAsync()).ShouldBe(content);
            missingFile.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await ScalarAsync<string>($"SELECT sha256 FROM \"ReceiptFiles\" WHERE id = '{present}'")).ShouldBe(Convert.ToHexStringLower(SHA256.HashData(content)));
            (await ScalarAsync<long>($"SELECT size_bytes FROM \"ReceiptFiles\" WHERE id = '{present}'")).ShouldBe(content.Length);
            (await ScalarAsync<string>($"SELECT storage_kind FROM \"ReceiptFiles\" WHERE id = '{present}'")).ShouldBe("local");
            (await ScalarAsync<string>($"SELECT storage_key FROM \"ReceiptFiles\" WHERE id = '{present}'")).ShouldBe(present.ToString());
            (await CountAsync($"SELECT count(*) FROM \"ReceiptFiles\" WHERE id = '{missing}' AND sha256 IS NULL")).ShouldBe(1);
            File.ReadAllBytes(presentPath).ShouldBe(content);
        }
        finally
        {
            File.Delete(presentPath);
        }
    }

    [PostgresFact]
    public async Task Update_AddsOnlyNullableColumnsSoThePreviousVersionKeepsRunning()
    {
        // Arrange
        MigrateTo(PreviousMigration);

        // Act
        Migrate();

        // Assert
        (await CountAsync("SELECT count(*) FROM information_schema.columns WHERE table_name = 'ReceiptFiles' AND column_name IN ('size_bytes', 'sha256', 'storage_kind', 'storage_key', 'uploaded_at') AND is_nullable = 'YES'")).ShouldBe(5);
        (await CountAsync("SELECT count(*) FROM information_schema.columns WHERE table_name = 'ReceiptFiles' AND column_name IN ('size_bytes', 'sha256', 'storage_kind', 'storage_key', 'uploaded_at') AND column_default IS NOT NULL")).ShouldBe(0);
    }

    private AppDbContext CreateContext()
    {
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connection).Options, TimeProvider.System);
    }

    private void MigrateTo(string migration)
    {
        using AppDbContext db = CreateContext();
        db.GetService<IMigrator>().Migrate(migration);
    }

    private void Migrate()
    {
        using AppDbContext db = CreateContext();
        db.Database.Migrate();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<long> CountAsync(string sql)
    {
        return await ScalarAsync<long>(sql);
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    private Task InsertReceiptFileAsync(Guid id, Guid receiptId)
    {
        return ExecuteAsync($"INSERT INTO \"ReceiptFiles\" (id, created_at, tenant_id, receipt_id, content_type, position) VALUES ('{id}', now(), '{TenantEntity.DefaultId}', '{receiptId}', 'application/pdf', 0)");
    }

    private async Task<Guid> InsertUserAsync(string username)
    {
        Guid id = Guid.NewGuid();
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(
            "INSERT INTO \"Users\" (id, created_at, tenant_id, username, email, password_hash, role, failed_attempts, totp_enabled, session_version) " +
            "VALUES (@id, now(), @tenant, @username, @email, @hash, 'ADMIN', 0, false, 0)", connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", TenantEntity.DefaultId);
        command.Parameters.AddWithValue("username", username);
        command.Parameters.AddWithValue("email", _crypto.Encrypt(string.Empty));
        command.Parameters.AddWithValue("hash", CryptoService.HashPassword(Password));
        await command.ExecuteNonQueryAsync();
        return id;
    }
}

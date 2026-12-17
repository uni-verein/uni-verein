using System.Net;
using System.Net.Http.Json;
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
using UniVerein.Api.Services.Calendar;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantUpdatePathTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261212154348_MultiTenancyHardening";
    private const string Password = "Old-Password-1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _databaseName = $"uv_tenants_{Guid.NewGuid():N}";
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly CryptoService _crypto;
    private string _connection = string.Empty;

    public TenantUpdatePathTests()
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
    public async Task Update_KeepsPublicUrlsAndTokensWorkingForAnyHostHeader()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid admin = await InsertUserAsync("Admin");
        const string feedToken = "a-feed-token-handed-out-by-the-previous-version";
        await ExecuteAsync($"INSERT INTO \"CalendarFeedTokens\" (id, created_at, tenant_id, user_id, token_hash) VALUES ('{Guid.NewGuid()}', now(), '{TenantEntity.DefaultId}', '{admin}', '{CalendarPublicService.HashToken(feedToken)}')");

        // Act
        Migrate();
        await using PostgresApplicationFactory factory = new(_connection);
        await UserIdentityBackfillService.RunForAllTenantsAsync(factory.Services.GetRequiredService<IServiceScopeFactory>());

        // Assert
        foreach (string host in new[] { "localhost", "club.example.org", "203.0.113.7:8095", "other.invalid" })
        {
            HttpClient client = factory.CreateClient();
            client.DefaultRequestHeaders.Host = host;

            (await client.GetAsync($"/calendar/feed/{feedToken}.ics")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await client.GetAsync("/setup/status")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = "Admin", Password = Password })).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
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

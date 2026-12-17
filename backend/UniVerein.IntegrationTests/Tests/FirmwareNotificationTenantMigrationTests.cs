using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Shouldly;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class FirmwareNotificationTenantMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261212154348_MultiTenancyHardening";

    private readonly string _databaseName = $"uv_firmware_{Guid.NewGuid():N}";
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private string _connection = string.Empty;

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
    public async Task Update_FillsExistingNotificationsWithTheTenantOfTheirUser()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        Guid otherTenant = Guid.NewGuid();
        await ExecuteAsync($"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{otherTenant}', now(), 'Other')");
        Guid version = await InsertFirmwareVersionAsync("2.0.0");
        Guid defaultUser = await InsertUserAsync("default-admin", TenantEntity.DefaultId);
        Guid otherUser = await InsertUserAsync("other-admin", otherTenant);
        Guid deletedOtherUser = await InsertUserAsync("deleted-other-admin", otherTenant, deleted: true);
        Guid defaultNotification = await InsertNotificationAsync(version, defaultUser);
        Guid otherNotification = await InsertNotificationAsync(version, otherUser);
        Guid deletedUserNotification = await InsertNotificationAsync(version, deletedOtherUser);

        // Act
        Exception? error = Record.Exception(Migrate);

        // Assert
        error.ShouldBeNull();
        (await ScalarAsync<long>("SELECT count(*) FROM \"FirmwareVersionNotifications\"")).ShouldBe(3);
        (await ScalarAsync<Guid>($"SELECT tenant_id FROM \"FirmwareVersionNotifications\" WHERE id = '{defaultNotification}'")).ShouldBe(TenantEntity.DefaultId);
        (await ScalarAsync<Guid>($"SELECT tenant_id FROM \"FirmwareVersionNotifications\" WHERE id = '{otherNotification}'")).ShouldBe(otherTenant);
        (await ScalarAsync<Guid>($"SELECT tenant_id FROM \"FirmwareVersionNotifications\" WHERE id = '{deletedUserNotification}'")).ShouldBe(otherTenant);
        (await ScalarAsync<long>("SELECT count(*) FROM \"FirmwareVersions\"")).ShouldBe(1);
    }

    [PostgresFact]
    public async Task Update_MakesTheColumnRequiredAndKeepsTheConstraints()
    {
        // Arrange
        MigrateTo(PreviousMigration);

        // Act
        Migrate();

        // Assert
        (await ScalarAsync<string>("SELECT is_nullable FROM information_schema.columns WHERE table_name = 'FirmwareVersionNotifications' AND column_name = 'tenant_id'")).ShouldBe("NO");
        (await ScalarAsync<long>("SELECT count(*) FROM pg_constraint WHERE conname = 'FK_FirmwareVersionNotifications_Tenants_tenant_id'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM pg_indexes WHERE indexname = 'IX_FirmwareVersionNotifications_tenant_id'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM pg_indexes WHERE indexname = 'IX_FirmwareVersionNotifications_firmware_version_id_user_id' AND indexdef LIKE 'CREATE UNIQUE INDEX%'")).ShouldBe(1);
    }

    [PostgresFact]
    public async Task Update_OnADatabaseWithoutNotifications_Succeeds()
    {
        // Arrange
        MigrateTo(PreviousMigration);

        // Act
        Exception? error = Record.Exception(Migrate);

        // Assert
        error.ShouldBeNull();
        (await ScalarAsync<long>("SELECT count(*) FROM \"FirmwareVersionNotifications\"")).ShouldBe(0);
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

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default! : (T)value;
    }

    private async Task<Guid> InsertFirmwareVersionAsync(string version)
    {
        Guid id = Guid.NewGuid();
        await ExecuteAsync(
            $"INSERT INTO \"FirmwareVersions\" (id, created_at, version, tag_name, published_at) VALUES ('{id}', now(), '{version}', '{version}', now())");
        return id;
    }

    private async Task<Guid> InsertUserAsync(string username, Guid tenantId, bool deleted = false)
    {
        Guid id = Guid.NewGuid();
        await ExecuteAsync(
            "INSERT INTO \"Users\" (id, created_at, deleted_at, tenant_id, username, email, password_hash, role, failed_attempts, totp_enabled, session_version) " +
            $"VALUES ('{id}', now(), {(deleted ? "now()" : "NULL")}, '{tenantId}', '{username}', 'x', 'x', 'ADMIN', 0, false, 0)");
        return id;
    }

    private async Task<Guid> InsertNotificationAsync(Guid firmwareVersionId, Guid userId)
    {
        Guid id = Guid.NewGuid();
        await ExecuteAsync(
            "INSERT INTO \"FirmwareVersionNotifications\" (id, created_at, user_id, firmware_version_id) " +
            $"VALUES ('{id}', now(), '{userId}', '{firmwareVersionId}')");
        return id;
    }
}

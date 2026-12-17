using System.Text;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Shouldly;
using UniVerein.Api.Backup;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class BackupRestoreOnUpgradedSchemaTests : IAsyncLifetime
{
    private const string OldDump = """
        DROP TABLE IF EXISTS public."Users";
        CREATE TABLE public."Users" (id uuid PRIMARY KEY, username text NOT NULL);
        INSERT INTO public."Users" (id, username) VALUES ('11111111-1111-1111-1111-111111111111', 'from-backup');
        """;

    private readonly string _databaseName = $"uv_restore_{Guid.NewGuid():N}";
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
    public async Task Restore_OfADumpWithoutATableOfTheCurrentSchema_ReplacesTheWholeDatabase()
    {
        // Arrange
        await ExecuteAsync("""
            CREATE TABLE "Users" (id uuid PRIMARY KEY, username text NOT NULL);
            CREATE TABLE "UserClaims" (id integer PRIMARY KEY, user_id uuid NOT NULL REFERENCES "Users" (id));
            INSERT INTO "Users" (id, username) VALUES ('22222222-2222-2222-2222-222222222222', 'current');
            """);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = _connection })
            .Build();
        PgDumpBackupProvider provider = new(configuration);
        await using MemoryStream dump = new(Encoding.UTF8.GetBytes(OldDump));

        // Act
        await provider.RestoreDatabaseAsync(dump);

        // Assert
        (await ScalarAsync("SELECT string_agg(username, ',') FROM \"Users\"")).ShouldBe("from-backup");
        (await ScalarAsync("SELECT to_regclass('public.\"UserClaims\"')::text")).ShouldBe(string.Empty);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string> ScalarAsync(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() ?? string.Empty;
    }
}

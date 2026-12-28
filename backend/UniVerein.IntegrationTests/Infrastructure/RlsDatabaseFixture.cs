using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UniVerein.DAL.Data;
using Xunit;

namespace UniVerein.IntegrationTests.Infrastructure;

public class RlsDatabaseFixture : IAsyncLifetime
{
    private const string RolePassword = "rls-test-password";

    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private TenantRlsRoles _roles = new();
    private string _databaseName = string.Empty;

    internal string OwnerConnection { get; private set; } = string.Empty;
    internal string AppConnection { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        _databaseName = $"uv_contract_{_suffix}";
        _roles = new TenantRlsRoles($"uv_capp_{_suffix}", $"uv_cmig_{_suffix}", $"uv_cwork_{_suffix}");
        await ExecuteAsync(_serverConnection, $"CREATE DATABASE \"{_databaseName}\"");
        OwnerConnection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName, MaxPoolSize = 20 }.ToString();
        AppConnection = new NpgsqlConnectionStringBuilder(_serverConnection)
        { Database = _databaseName, Username = _roles.AppRole, Password = RolePassword, MaxPoolSize = 20 }.ToString();

        await using (AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(OwnerConnection).Options, TimeProvider.System))
            await db.Database.MigrateAsync();

        await ExecuteAsync(_serverConnection, $"CREATE ROLE \"{_roles.AppRole}\" LOGIN PASSWORD '{RolePassword}'");
        await ExecuteAsync(_serverConnection, $"CREATE ROLE \"{_roles.MigratorRole}\" LOGIN PASSWORD '{RolePassword}'");
        await ExecuteAsync(_serverConnection, $"CREATE ROLE \"{_roles.WorkerRole}\" LOGIN BYPASSRLS PASSWORD '{RolePassword}'");

        await using PostgresApplicationFactory factory = new(OwnerConnection);
        using IServiceScope scope = factory.Services.CreateScope();
        await ExecuteAsync(OwnerConnection, scope.ServiceProvider.GetRequiredService<DatabaseAdministration>().GenerateRowLevelSecurityScript(_roles));
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(_serverConnection, $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)");
        foreach (string role in new[] { _roles.AppRole, _roles.MigratorRole, _roles.WorkerRole })
            await ExecuteAsync(_serverConnection, $"DROP OWNED BY \"{role}\"; DROP ROLE IF EXISTS \"{role}\"");
    }

    internal static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    internal static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    internal static async Task<long> CountAsync(NpgsqlConnection connection, string sql)
    {
        await using NpgsqlCommand command = new(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}

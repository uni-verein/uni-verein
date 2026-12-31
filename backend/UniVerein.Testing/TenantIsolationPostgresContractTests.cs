using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.DAL.Data;
using Xunit;

namespace UniVerein.Testing;

public abstract class TenantIsolationPostgresContractTests<TEntryPoint> : TenantIsolationContract<TEntryPoint>,
    IClassFixture<RlsDatabaseFixture<TEntryPoint>>
    where TEntryPoint : class
{
    protected TenantIsolationPostgresContractTests(RlsDatabaseFixture<TEntryPoint> database)
    {
        Database = database;
    }

    protected RlsDatabaseFixture<TEntryPoint> Database { get; }

    protected virtual PostgresApplicationFactory<TEntryPoint> CreateFactory(string connectionString, bool rowLevelSecurity)
    {
        return new PostgresApplicationFactory<TEntryPoint>(connectionString, rowLevelSecurity);
    }

    [PostgresTheory]
    [MemberData(nameof(TenantIsolationChecks.All), MemberType = typeof(TenantIsolationChecks))]
    public async Task TheContract_HoldsWithTheEntityFrameworkFiltersAndRowLevelSecurity(string check)
    {
        // Arrange
        await using PostgresApplicationFactory<TEntryPoint> factory = CreateFactory(Database.AppConnection, rowLevelSecurity: true);
        await using TenantContractHost host = CreateHost(factory);

        // Act
        List<string> violations = await CollectViolationsAsync(host, check);

        // Assert
        violations.ShouldBeEmpty();
    }

    [PostgresFact]
    public async Task EveryTenantTable_ShowsOnlyTheRowsOfTheCurrentTenantToTheApplicationRole()
    {
        // Arrange
        await using PostgresApplicationFactory<TEntryPoint> factory = CreateFactory(Database.AppConnection, rowLevelSecurity: true);
        await using TenantContractHost host = CreateHost(factory);
        ContractWorld world = await ContractWorld.CreateAsync(host);
        using IServiceScope scope = factory.Services.CreateScope();
        string[] tables = TenantRlsScriptGenerator.TenantTables(scope.ServiceProvider.GetRequiredService<AppDbContext>().Model).ToArray();
        List<string> violations = [];

        // Act
        await using NpgsqlConnection connection = new(Database.AppConnection);
        await connection.OpenAsync();
        foreach (string table in tables)
            if (await RlsDatabaseFixture<TEntryPoint>.CountAsync(connection, $"SELECT count(*) FROM \"{table}\"") != 0)
                violations.Add($"{table} shows rows without a tenant");

        await RlsDatabaseFixture<TEntryPoint>.ExecuteAsync(connection, $"SELECT set_config('app.tenant_id', '{world.Own.TenantId}', false)");
        foreach (string table in tables)
            if (await RlsDatabaseFixture<TEntryPoint>.CountAsync(connection, $"SELECT count(*) FROM \"{table}\" WHERE tenant_id <> '{world.Own.TenantId}'") != 0)
                violations.Add($"{table} shows rows of another tenant");

        // Assert
        tables.Length.ShouldBeGreaterThan(30);
        violations.ShouldBeEmpty();
    }
}

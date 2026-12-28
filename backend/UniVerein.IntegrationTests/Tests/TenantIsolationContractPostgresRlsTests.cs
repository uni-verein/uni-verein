using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.DAL.Data;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantIsolationContractPostgresRlsTests : TenantIsolationContractTests, IClassFixture<RlsDatabaseFixture>
{
    private readonly RlsDatabaseFixture _database;

    public TenantIsolationContractPostgresRlsTests(RlsDatabaseFixture database)
    {
        _database = database;
    }

    [PostgresTheory]
    [MemberData(nameof(Checks))]
    public async Task TheContract_HoldsWithTheEntityFrameworkFiltersAndRowLevelSecurity(string check)
    {
        // Arrange
        await using PostgresApplicationFactory factory = new(_database.AppConnection, rowLevelSecurity: true);
        await using TenantContractHost host = new(factory);

        // Act
        List<string> violations = await CollectViolationsAsync(host, check);

        // Assert
        violations.ShouldBeEmpty();
    }

    [PostgresFact]
    public async Task EveryTenantTable_ShowsOnlyTheRowsOfTheCurrentTenantToTheApplicationRole()
    {
        // Arrange
        await using PostgresApplicationFactory factory = new(_database.AppConnection, rowLevelSecurity: true);
        await using TenantContractHost host = new(factory);
        ContractWorld world = await ContractWorld.CreateAsync(host);
        using IServiceScope scope = factory.Services.CreateScope();
        string[] tables = TenantRlsScriptGenerator.TenantTables(scope.ServiceProvider.GetRequiredService<AppDbContext>().Model).ToArray();
        List<string> violations = [];

        // Act
        await using NpgsqlConnection connection = new(_database.AppConnection);
        await connection.OpenAsync();
        foreach (string table in tables)
            if (await RlsDatabaseFixture.CountAsync(connection, $"SELECT count(*) FROM \"{table}\"") != 0)
                violations.Add($"{table} shows rows without a tenant");

        await RlsDatabaseFixture.ExecuteAsync(connection, $"SELECT set_config('app.tenant_id', '{world.Own.TenantId}', false)");
        foreach (string table in tables)
            if (await RlsDatabaseFixture.CountAsync(connection, $"SELECT count(*) FROM \"{table}\" WHERE tenant_id <> '{world.Own.TenantId}'") != 0)
                violations.Add($"{table} shows rows of another tenant");

        // Assert
        tables.Length.ShouldBeGreaterThan(30);
        violations.ShouldBeEmpty();
    }

    [PostgresFact]
    public async Task ABypassedEntityFrameworkFilter_IsCaughtByTheContract()
    {
        // Arrange
        await using PostgresApplicationFactory factory = new(_database.OwnerConnection, withLeakingEndpoint: true);
        await using TenantContractHost host = new(factory);

        // Act
        List<string> violations = await CollectViolationsAsync(host, Lists);

        // Assert
        violations.ShouldContain(x => x.Contains(ContractLeakController.Route));
    }

    [PostgresFact]
    public async Task ABypassedEntityFrameworkFilter_IsContainedByRowLevelSecurity()
    {
        // Arrange
        await using PostgresApplicationFactory factory = new(_database.AppConnection, rowLevelSecurity: true, withLeakingEndpoint: true);
        await using TenantContractHost host = new(factory);
        ContractWorld world = await ContractWorld.CreateAsync(host);

        // Act
        HttpResponseMessage leak = await host.ClientFor(world.Own).GetAsync(ContractLeakController.Route);
        string body = await leak.Content.ReadAsStringAsync();
        List<string> violations = await ListViolationsAsync(world);

        // Assert
        leak.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
        body.ShouldContain(ContractWorld.OwnMarker);
        body.ShouldNotContain("Foreign");
        violations.ShouldBeEmpty();
    }
}

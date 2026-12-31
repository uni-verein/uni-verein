using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api;
using UniVerein.IntegrationTests.Infrastructure;

namespace UniVerein.IntegrationTests.Tests;

public class TenantIsolationContractPostgresRlsTests : TenantIsolationPostgresContractTests<Program>
{
    public TenantIsolationContractPostgresRlsTests(RlsDatabaseFixture<Program> database)
        : base(database)
    {
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(ContractLeakController).Assembly);
    }

    [PostgresFact]
    public async Task ABypassedEntityFrameworkFilter_IsCaughtByTheContract()
    {
        // Arrange
        await using PostgresApplicationFactory<Program> factory = CreateFactory(Database.OwnerConnection, rowLevelSecurity: false);
        await using TenantContractHost host = CreateHost(factory);

        // Act
        List<string> violations = await CollectViolationsAsync(host, TenantIsolationChecks.Lists);

        // Assert
        violations.ShouldContain(x => x.Contains(ContractLeakController.Route));
    }

    [PostgresFact]
    public async Task ABypassedEntityFrameworkFilter_IsContainedByRowLevelSecurity()
    {
        // Arrange
        await using PostgresApplicationFactory<Program> factory = CreateFactory(Database.AppConnection, rowLevelSecurity: true);
        await using TenantContractHost host = CreateHost(factory);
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

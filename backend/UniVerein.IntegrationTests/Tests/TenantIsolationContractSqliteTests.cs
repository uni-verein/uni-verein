using Shouldly;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class TenantIsolationContractSqliteTests : TenantIsolationContractTests, IClassFixture<UniVereinWebApplicationFactory>, IAsyncLifetime
{
    private readonly UniVereinWebApplicationFactory _factory;

    public TenantIsolationContractSqliteTests(UniVereinWebApplicationFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        await _factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync()
    {
        return Task.CompletedTask;
    }

    [Theory]
    [MemberData(nameof(Checks))]
    public async Task TheContract_HoldsWithTheEntityFrameworkFilters(string check)
    {
        // Arrange
        await using TenantContractHost host = new(_factory);

        // Act
        List<string> violations = await CollectViolationsAsync(host, check);

        // Assert
        violations.ShouldBeEmpty();
    }
}

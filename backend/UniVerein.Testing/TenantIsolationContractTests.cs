using Shouldly;
using Xunit;

namespace UniVerein.Testing;

public abstract class TenantIsolationContractTests<TEntryPoint> : TenantIsolationContract<TEntryPoint>, IAsyncLifetime
    where TEntryPoint : class
{
    private readonly UniVereinWebApplicationFactory<TEntryPoint> _factory;

    protected TenantIsolationContractTests(UniVereinWebApplicationFactory<TEntryPoint> factory)
    {
        _factory = factory;
    }

    public virtual async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        await _factory.ResetDatabaseAsync();
    }

    public virtual Task DisposeAsync()
    {
        return Task.CompletedTask;
    }

    [Theory]
    [MemberData(nameof(TenantIsolationChecks.All), MemberType = typeof(TenantIsolationChecks))]
    public async Task TheContract_HoldsWithTheEntityFrameworkFilters(string check)
    {
        // Arrange
        await using TenantContractHost host = CreateHost(_factory);

        // Act
        List<string> violations = await CollectViolationsAsync(host, check);

        // Assert
        violations.ShouldBeEmpty();
    }
}

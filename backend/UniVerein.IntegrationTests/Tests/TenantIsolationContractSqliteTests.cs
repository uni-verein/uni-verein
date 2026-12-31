using UniVerein.Api;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class TenantIsolationContractSqliteTests : TenantIsolationContractTests<Program>, IClassFixture<UniVereinWebApplicationFactory>
{
    public TenantIsolationContractSqliteTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }
}

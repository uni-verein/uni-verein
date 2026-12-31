using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api;
using UniVerein.Testing;

namespace UniVerein.SampleHostTests;

public class SamplePostgresContractTests : TenantIsolationPostgresContractTests<Program>
{
    private readonly SampleTenantDirectory _directory = new();

    public SamplePostgresContractTests(RlsDatabaseFixture<Program> database)
        : base(database)
    {
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        SampleHostContracts.Replace(services, _directory);
    }

    protected override Task<string> ProvisionTenantAsync(IServiceProvider services, Guid tenantId, string name)
    {
        return Task.FromResult(SampleHostContracts.ProvisionTenant(_directory, tenantId));
    }
}

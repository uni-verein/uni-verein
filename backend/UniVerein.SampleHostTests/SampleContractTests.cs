using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api;
using UniVerein.Testing;
using Xunit;

namespace UniVerein.SampleHostTests;

public class SampleContractTests : TenantIsolationContractTests<Program>,
    IClassFixture<UniVereinWebApplicationFactory<Program>>
{
    private readonly SampleTenantDirectory _directory = new();

    public SampleContractTests(UniVereinWebApplicationFactory<Program> factory)
        : base(factory)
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

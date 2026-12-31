using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.Api.Storage;
using UniVerein.Api.Tenancy;

namespace UniVerein.SampleHostTests;

public static class SampleHostContracts
{
    public static void Replace(IServiceCollection services, SampleTenantDirectory directory)
    {
        services.AddSingleton(directory);
        services.Replace(ServiceDescriptor.Scoped<ITenantResolver, SampleTenantResolver>());
        services.Replace(ServiceDescriptor.Singleton<IFileStorage, InMemoryFileStorage>());
    }

    public static string ProvisionTenant(SampleTenantDirectory directory, Guid tenantId)
    {
        string host = $"{tenantId:N}.sample.test";
        directory.Add(host, tenantId);
        return host;
    }
}

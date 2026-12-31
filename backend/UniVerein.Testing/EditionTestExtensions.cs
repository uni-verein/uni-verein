using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.Api.Editions;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Entities;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Testing;

public static class EditionTestExtensions
{
    public static WebApplicationFactory<TEntryPoint> WithEdition<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory, Edition edition, TestTenantHosts? hosts = null)
        where TEntryPoint : class
    {
        if (edition != Edition.MANAGED)
            return factory.WithEditionOnly(edition);

        if (hosts == null)
        {
            hosts = new TestTenantHosts();
            hosts.Add("localhost", TenantEntity.DefaultId);
        }

        return factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEditionInfo>();
            services.AddSingleton<IEditionInfo>(new EditionInfo(edition));
            services.RemoveAll<TestTenantHosts>();
            services.AddSingleton(hosts);
            services.RemoveAll<ITenantResolver>();
            services.AddScoped<ITenantResolver, TestHostTenantResolver>();
        }));
    }

    public static WebApplicationFactory<TEntryPoint> WithEditionOnly<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory, Edition edition)
        where TEntryPoint : class
    {
        return factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEditionInfo>();
            services.AddSingleton<IEditionInfo>(new EditionInfo(edition));
        }));
    }
}

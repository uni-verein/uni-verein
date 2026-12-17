using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.Api;
using UniVerein.Api.Editions;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Entities;
using UniVerein.Api.Models.Enums;

namespace UniVerein.IntegrationTests.Infrastructure;

public static class EditionTestExtensions
{
    public static WebApplicationFactory<Startup> WithEdition(this WebApplicationFactory<Startup> factory, Edition edition, TestTenantHosts? hosts = null)
    {
        if (edition != Edition.Managed)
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

    public static WebApplicationFactory<Startup> WithEditionOnly(this WebApplicationFactory<Startup> factory, Edition edition)
    {
        return factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEditionInfo>();
            services.AddSingleton<IEditionInfo>(new EditionInfo(edition));
        }));
    }
}

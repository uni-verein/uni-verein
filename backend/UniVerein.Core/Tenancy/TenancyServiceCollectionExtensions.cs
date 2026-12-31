using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.Api.Editions;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Tenancy;

public static class TenancyServiceCollectionExtensions
{
    public static IServiceCollection AddTenancy(this IServiceCollection services)
    {
        services.TryAddScoped<ITenantResolver, DefaultTenantResolver>();
        services.TryAddSingleton<IRateLimitKeyProvider>(sp => sp.GetRequiredService<IEditionInfo>().Edition == Edition.MANAGED
            ? new TenantRateLimitKeyProvider()
            : new ClientIpRateLimitKeyProvider());
        services.TryAddScoped<ITenantEnumerator, DatabaseTenantEnumerator>();
        services.TryAddSingleton<ITenantScopeFactory, TenantScopeFactory>();
        services.TryAddSingleton<HubConnectionTenants>();
        return services;
    }

    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app)
    {
        using (IServiceScope scope = app.ApplicationServices.CreateScope())
        {
            if (scope.ServiceProvider.GetRequiredService<IEditionInfo>().Edition == Edition.MANAGED
                && scope.ServiceProvider.GetRequiredService<ITenantResolver>() is DefaultTenantResolver)
                throw new InvalidOperationException(
                    "The edition Managed needs an ITenantResolver that the host registers. The default resolver always returns the default tenant and would mix the tenants.");
        }

        return app.UseMiddleware<TenantResolutionMiddleware>();
    }
}

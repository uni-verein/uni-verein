using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace UniVerein.Api.Editions;

public static class EditionServiceCollectionExtensions
{
    public static IServiceCollection AddEditions(this IServiceCollection services, IEditionInfo? edition)
    {
        if (edition != null)
            services.TryAddSingleton(edition);
        else
            services.TryAddSingleton<IEditionInfo>(sp => EditionInfo.FromConfiguration(sp.GetRequiredService<IConfiguration>()));

        services.TryAddSingleton<IFeatureGate, FeatureGate>();
        return services;
    }

    public static IApplicationBuilder UseFeatureGatedControllers(this IApplicationBuilder app)
    {
        ApplicationPartManager partManager = app.ApplicationServices.GetRequiredService<ApplicationPartManager>();
        partManager.FeatureProviders.Add(new FeatureGatedControllerFeatureProvider(app.ApplicationServices.GetRequiredService<IFeatureGate>(), app.ApplicationServices.GetRequiredService<IEditionInfo>()));
        return app;
    }
}

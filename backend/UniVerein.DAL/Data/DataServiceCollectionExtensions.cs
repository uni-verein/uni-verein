using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.DAL.Identity;

namespace UniVerein.DAL.Data;

public static class DataServiceCollectionExtensions
{
    public static IServiceCollection AddUniVereinData(this IServiceCollection services, Action<DbContextOptionsBuilder>? configureDatabase)
    {
        services.TryAddScoped<ITenantConnectionInitializer, NoOpTenantConnectionInitializer>();
        services.AddScoped(sp => new TenantConnectionInterceptor(
            sp.GetRequiredService<ITenantConnectionInitializer>(), sp.GetService<ITenantProvider>()));

        if (configureDatabase != null)
        {
            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                configureDatabase(options);
                options.AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
            });
        }

        services.AddScoped(sp => new TenantRepository(sp.GetRequiredService<AppDbContext>()));
        services.AddScoped(sp => new GlobalRepository(sp.GetRequiredService<AppDbContext>()));
        services.AddScoped(sp => new DatabaseAdministration(sp.GetRequiredService<AppDbContext>()));
        services.AddScoped(sp => new UserStore(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<IUserDataProtector>()));
        return services;
    }
}

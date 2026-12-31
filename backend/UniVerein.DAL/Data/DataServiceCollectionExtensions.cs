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
        services.TryAddScoped(sp => new TenantConnectionInterceptor(
            sp.GetRequiredService<ITenantConnectionInitializer>(), sp.GetService<ITenantContext>()));

        if (configureDatabase != null)
        {
            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                configureDatabase(options);
                options.AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
            });
        }

        services.TryAddScoped(sp => new TenantRepository(sp.GetRequiredService<AppDbContext>()));
        services.TryAddScoped(sp => new GlobalRepository(sp.GetRequiredService<AppDbContext>()));
        services.TryAddScoped(sp => new DatabaseAdministration(sp.GetRequiredService<AppDbContext>()));
        services.TryAddScoped(sp => new UserStore(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<IUserDataProtector>()));
        return services;
    }
}

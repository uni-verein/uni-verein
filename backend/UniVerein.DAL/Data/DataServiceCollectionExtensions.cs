using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace UniVerein.DAL.Data;

public static class DataServiceCollectionExtensions
{
    public static IServiceCollection AddUniVereinData(this IServiceCollection services, Action<DbContextOptionsBuilder>? configureDatabase)
    {
        if (configureDatabase != null)
            services.AddDbContext<AppDbContext>(configureDatabase);

        services.AddScoped(sp => new TenantRepository(sp.GetRequiredService<AppDbContext>()));
        services.AddScoped(sp => new GlobalRepository(sp.GetRequiredService<AppDbContext>()));
        services.AddScoped(sp => new DatabaseAdministration(sp.GetRequiredService<AppDbContext>()));
        return services;
    }
}

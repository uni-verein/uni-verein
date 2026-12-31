using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using UniVerein.Api.Extensions;
using UniVerein.Api.Persistence;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Demo;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Hosting;

public static class UniVereinHostExtensions
{
    public static async Task InitializeUniVereinCoreAsync(this IHost host)
    {
        IConfiguration configuration = host.Services.GetRequiredService<IConfiguration>();
        IHostEnvironment environment = host.Services.GetRequiredService<IHostEnvironment>();

        using (IServiceScope scope = host.Services.CreateScope())
        {
            DatabaseAdministration database = scope.ServiceProvider.GetRequiredService<DatabaseAdministration>();
            GlobalRepository globalRepo = scope.ServiceProvider.GetRequiredService<GlobalRepository>();

            if (environment.IsEnvironment("Testing"))
            {
                database.EnsureCreated();
                await DefaultDataSeeder.EnsureDefaultTenantAsync(globalRepo);
            }
            else
            {
                await scope.ServiceProvider.GetRequiredService<ITenantMigrationRunner>().MigrateAsync();
                bool demoReset = DemoMode.IsResetEnabled(configuration) &&
                                 await scope.ServiceProvider.GetRequiredService<DemoDataService>().ResetAsync();
                if (!demoReset)
                {
                    await DefaultDataSeeder.SeedAsync(globalRepo, scope.ServiceProvider.GetRequiredService<TenantRepository>(),
                        scope.ServiceProvider.GetRequiredService<IPasswordHasher<UserEntity>>());
                    await host.Services.GetRequiredService<IServiceScopeFactory>().ForEachTenantAsync(async services =>
                        await services.GetRequiredService<IReferenceDataSeeder>().SeedAsync(services.GetRequiredService<TenantRepository>()));
                }
                await UserIdentityBackfillService.RunForAllTenantsAsync(host.Services.GetRequiredService<IServiceScopeFactory>());
            }
        }

        if (configuration.GetValue<bool>(TenancyOptions.RowLevelSecurityKey))
        {
            using IServiceScope rlsScope = host.Services.CreateScope();
            RowLevelSecurityReport report = await rlsScope.ServiceProvider.GetRequiredService<DatabaseAdministration>().VerifyRowLevelSecurityAsync();
            if (report.IsSecure)
                Log.Information("Row Level Security is active for every tenant table.");
            foreach (string problem in report.Problems)
                Log.Error("Row Level Security: {Problem}", problem);
        }
    }
}

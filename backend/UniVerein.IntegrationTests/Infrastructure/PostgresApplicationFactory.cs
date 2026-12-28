using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using UniVerein.Api;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Calendar;
using UniVerein.Api.Services.Firmware;
using UniVerein.Api.Services.Receipts;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class PostgresApplicationFactory : WebApplicationFactory<Startup>
{
    private static readonly string TestDirectory =
        Path.GetDirectoryName(typeof(PostgresApplicationFactory).Assembly.Location)!;

    private readonly string _connectionString;
    private readonly bool _rowLevelSecurity;
    private readonly bool _withLeakingEndpoint;

    public PostgresApplicationFactory(string connectionString, bool rowLevelSecurity = false, bool withLeakingEndpoint = false)
    {
        _connectionString = connectionString;
        _rowLevelSecurity = rowLevelSecurity;
        _withLeakingEndpoint = withLeakingEndpoint;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddJsonFile(Path.Combine(TestDirectory, "appsettings.Testing.json"), optional: false, reloadOnChange: false);
            if (_rowLevelSecurity)
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = _connectionString,
                    [TenancyOptions.RowLevelSecurityKey] = "true"
                });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<MailService>();
            services.AddScoped<MailService, FakeMailService>();
            services.AddTransient<IStartupFilter, ReverseProxyPeerStartupFilter>();
            if (_withLeakingEndpoint)
                services.AddControllers().AddApplicationPart(typeof(ContractLeakController).Assembly);

            Type[] timerServices =
            [
                typeof(ContributionBackgroundService), typeof(FirmwareCheckBackgroundService),
                typeof(PendingSelfEnrollmentCleanupService), typeof(CalendarReminderBackgroundService),
                typeof(ReceiptFileMaintenanceService)
            ];
            foreach (ServiceDescriptor descriptor in services
                         .Where(d => d.ServiceType == typeof(IHostedService) &&
                                     d.ImplementationType != null && timerServices.Contains(d.ImplementationType))
                         .ToList())
                services.Remove(descriptor);

            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                options.UseNpgsql(_connectionString);
                options.AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
            });
        });
    }
}

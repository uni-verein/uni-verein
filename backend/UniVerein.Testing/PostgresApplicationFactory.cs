using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Calendar;
using UniVerein.Api.Services.Firmware;
using UniVerein.Api.Services.Receipts;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;

namespace UniVerein.Testing;

public class PostgresApplicationFactory<TEntryPoint> : WebApplicationFactory<TEntryPoint>
    where TEntryPoint : class
{
    private readonly string _connectionString;
    private readonly bool _rowLevelSecurity;

    public PostgresApplicationFactory(string connectionString, bool rowLevelSecurity = false)
    {
        _connectionString = connectionString;
        _rowLevelSecurity = rowLevelSecurity;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddUniVereinTestSettings();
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

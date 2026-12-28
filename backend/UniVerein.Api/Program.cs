using System;
using UniVerein.Api;
using UniVerein.Api.Extensions;
using UniVerein.Api.Persistence;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Demo;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console(new SanitizingTextFormatter(ConsoleOutputTemplate))
    .CreateLogger();

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog((ctx, services, config) =>
    {
        config
            .ReadFrom.Configuration(ctx.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithEnvironmentName()
            .WriteTo.Console(new SanitizingTextFormatter(ConsoleOutputTemplate))
            .WriteTo.File(
                formatter: new SanitizingTextFormatter("{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {Message:lj}"),
                path: "/app/logs/uni-verein-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7
            );
    });
    builder.WebHost.UseUrls("http://0.0.0.0:8095");

    Startup startup = new Startup(builder.Configuration);
    startup.ConfigureServices(builder.Services);

    WebApplication app = builder.Build();
    Log.Information("UniVerein {Version} starting in environment {Environment}.",
        builder.Configuration["Version"] ?? "unknown", app.Environment.EnvironmentName);
    startup.Configure(app);

    using (IServiceScope scope = app.Services.CreateScope())
    {
        DatabaseAdministration database = scope.ServiceProvider.GetRequiredService<DatabaseAdministration>();
        GlobalRepository globalRepo = scope.ServiceProvider.GetRequiredService<GlobalRepository>();

        if (app.Environment.IsEnvironment("Testing"))
        {
            database.EnsureCreated();
            await DefaultDataSeeder.EnsureDefaultTenantAsync(globalRepo);
        }
        else
        {
            await scope.ServiceProvider.GetRequiredService<ITenantMigrationRunner>().MigrateAsync();
            bool demoReset = DemoMode.IsResetEnabled(app.Configuration) &&
                             await scope.ServiceProvider.GetRequiredService<DemoDataService>().ResetAsync();
            if (!demoReset)
            {
                await DefaultDataSeeder.SeedAsync(globalRepo, scope.ServiceProvider.GetRequiredService<TenantRepository>(),
                    scope.ServiceProvider.GetRequiredService<IPasswordHasher<UserEntity>>());
                await app.Services.GetRequiredService<IServiceScopeFactory>().ForEachTenantAsync(async services =>
                    await services.GetRequiredService<IReferenceDataSeeder>().SeedAsync(services.GetRequiredService<TenantRepository>()));
            }
            await UserIdentityBackfillService.RunForAllTenantsAsync(app.Services.GetRequiredService<IServiceScopeFactory>());
        }
    }

    if (app.Configuration.GetValue<bool>(TenancyOptions.RowLevelSecurityKey))
    {
        using IServiceScope rlsScope = app.Services.CreateScope();
        RowLevelSecurityReport report = await rlsScope.ServiceProvider.GetRequiredService<DatabaseAdministration>().VerifyRowLevelSecurityAsync();
        if (report.IsSecure)
            Log.Information("Row Level Security is active for every tenant table.");
        foreach (string problem in report.Problems)
            Log.Error("Row Level Security: {Problem}", problem);
    }

    app.MapGet("/health", () => Results.Ok()).AllowAnonymous();
    app.MapControllers().RequireCors("AllowFrontend");
    app.MapHub<EmailProgressHub>("/emailProgress");
    app.Run();
}
catch (Exception ex)
    when (ex is not OperationCanceledException && ex.GetType().Name != "StopTheHostException")
{
    Log.Fatal(ex, "Host terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program
{
    private const string ConsoleOutputTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}";
}
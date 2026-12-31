using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Serilog;
using UniVerein.Api.Hosting;
using UniVerein.Api.Services;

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

    builder.Services.AddUniVereinCore(builder.Configuration);

    WebApplication app = builder.Build();
    Log.Information("UniVerein {Version} starting in environment {Environment}.",
        builder.Configuration["Version"] ?? "unknown", app.Environment.EnvironmentName);
    app.UseUniVereinCore();
    await app.InitializeUniVereinCoreAsync();
    app.MapUniVereinCore();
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

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using IPNetwork = System.Net.IPNetwork;

namespace UniVerein.Api.Hosting;

public static class UniVereinApplicationBuilderExtensions
{
    public static IApplicationBuilder UseUniVereinCore(this IApplicationBuilder app)
    {
        app.UseFeatureGatedControllers();

        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardedForHeaderName = "X-Real-IP",
            KnownIPNetworks =
            {
                IPNetwork.Parse("172.16.0.0/12"),
                IPNetwork.Parse("192.168.0.0/16")
            }
        });

        app.UseSerilogRequestLogging(options =>
        {
            options.GetLevel = RequestLogLevel.GetLevel;
            options.GetMessageTemplateProperties = RequestLogSanitizer.GetMessageTemplateProperties;
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                TenantResolution? resolution = httpContext.GetTenantResolution();
                if (resolution != null)
                    diagnosticContext.Set("TenantId", resolution.TenantId);
            };
        });
        app.UseExceptionHandler();

        app.UseCors("AllowFrontend");
        app.UseTenantResolution();
        app.ApplicationServices.GetRequiredService<UniVereinOptions>().BeforeAuthentication?.Invoke(app);
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        return app;
    }
}

using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Serilog.Context;
using UniVerein.Api.Extensions;

namespace UniVerein.Api.Tenancy;

public class TenantResolutionMiddleware
{
    public const string HealthPath = "/health";

    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ITenantResolver resolver, TenantContext tenant)
    {
        if (context.Request.Path.Equals(HealthPath))
        {
            await _next(context);
            return;
        }

        TenantResolution? resolution = await resolver.ResolveAsync(context, context.RequestAborted);
        if (resolution == null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        tenant.TenantId = resolution.TenantId;
        context.SetTenantResolution(resolution);

        using (LogContext.PushProperty("TenantId", resolution.TenantId))
            await _next(context);
    }
}

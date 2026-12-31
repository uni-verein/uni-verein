using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using UniVerein.Api.Services;

namespace UniVerein.Api.Hosting;

public static class UniVereinEndpointRouteBuilderExtensions
{
    public static IEndpointRouteBuilder MapUniVereinCore(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health", () => Results.Ok()).AllowAnonymous();
        endpoints.MapControllers().RequireCors("AllowFrontend");
        endpoints.MapHub<EmailProgressHub>("/emailProgress");

        return endpoints;
    }
}

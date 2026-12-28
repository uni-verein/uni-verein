using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.IntegrationTests.Infrastructure;

internal static class EndpointInventory
{
    private const string AnyMethod = "ANY";
    private const string DisabledRateLimit = "disabled";

    public static IReadOnlyList<EndpointDescriptor> Read(IServiceProvider services)
    {
        return services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .SelectMany(Describe)
            .DistinctBy(x => (x.Method, x.Route))
            .OrderBy(x => x.Route, StringComparer.Ordinal)
            .ThenBy(x => x.Method, StringComparer.Ordinal)
            .ToList();
    }

    private static IEnumerable<EndpointDescriptor> Describe(RouteEndpoint endpoint)
    {
        string route = "/" + (endpoint.RoutePattern.RawText ?? string.Empty).TrimStart('/');
        bool anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null;
        IReadOnlyList<UserRole> roles = anonymous ? EndpointDescriptor.AllRoles : AllowedRoles(endpoint);
        string? rateLimit = endpoint.Metadata.GetMetadata<DisableRateLimitingAttribute>() != null
            ? DisabledRateLimit
            : endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        IReadOnlyList<string> methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [AnyMethod];

        return methods.Select(method => new EndpointDescriptor(method, route, anonymous, roles, rateLimit));
    }

    private static IReadOnlyList<UserRole> AllowedRoles(RouteEndpoint endpoint)
    {
        IEnumerable<UserRole> allowed = EndpointDescriptor.AllRoles;
        foreach (IAuthorizeData data in endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>())
        {
            if (!string.IsNullOrEmpty(data.Policy) || !string.IsNullOrEmpty(data.AuthenticationSchemes))
                throw new NotSupportedException($"{endpoint.DisplayName} uses a policy or authentication scheme. Teach EndpointInventory about it.");

            if (string.IsNullOrWhiteSpace(data.Roles))
                continue;

            string[] roles = data.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            allowed = allowed.Where(role => roles.Contains(role.ToString()));
        }

        return allowed.ToList();
    }
}

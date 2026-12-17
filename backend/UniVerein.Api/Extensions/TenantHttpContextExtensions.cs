using Microsoft.AspNetCore.Http;
using UniVerein.Api.Tenancy;

namespace UniVerein.Api.Extensions;

public static class TenantHttpContextExtensions
{
    private const string ItemKey = "UniVerein.TenantResolution";

    public static TenantResolution? GetTenantResolution(this HttpContext context)
    {
        return context.Items.TryGetValue(ItemKey, out object? value) ? value as TenantResolution : null;
    }

    public static void SetTenantResolution(this HttpContext context, TenantResolution resolution)
    {
        context.Items[ItemKey] = resolution;
    }
}

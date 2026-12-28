using System.Text.RegularExpressions;

namespace UniVerein.IntegrationTests.Infrastructure;

internal static class TenantIsolationCoverage
{
    private const string Public = "Public endpoint of a tenant host: the tenant comes from the host only and the input holds no ids of other records.";
    private const string OwnAccount = "Acts on the account of the caller only.";
    private const string Singleton = "Writes the one record of the tenant, the input holds no ids of other records.";
    private const string NoForeignIds = "Creates a record of the caller's tenant, the input holds no ids of other records.";
    private const string Operator = "Whole-installation operation of the ADMIN role (the operator of a standalone installation).";
    private const string Hub = "SignalR hub, covered by the hub case of the contract.";

    private static readonly Regex RouteParameter = new(@"\{[^}]+\}", RegexOptions.Compiled);

    public static readonly IReadOnlyDictionary<string, string> Exempt = new Dictionary<string, string>
    {
        ["POST /Import/upload"] = NoForeignIds,
        ["POST /auth/forgot-password"] = Public,
        ["POST /auth/invitation/accept"] = Public,
        ["POST /auth/login"] = Public,
        ["POST /auth/login/2fa"] = Public,
        ["POST /auth/logout"] = OwnAccount,
        ["POST /auth/reset-password"] = Public,
        ["POST /backup/restore"] = Operator,
        ["POST /calendar/categories"] = NoForeignIds,
        ["DELETE /calendar/feed/token"] = OwnAccount,
        ["POST /calendar/feed/token"] = OwnAccount,
        ["GET /calendar/feed/{token}.ics"] = Public,
        ["PUT /calendar/settings"] = Singleton,
        ["POST /contribution-plans"] = NoForeignIds,
        ["PUT /creditor-config"] = Singleton,
        ["ANY /emailProgress"] = Hub,
        ["ANY /emailProgress/negotiate"] = Hub,
        ["PUT /enroll-form-settings"] = Singleton,
        ["POST /income-categories"] = NoForeignIds,
        ["POST /link"] = NoForeignIds,
        ["PUT /mail"] = Singleton,
        ["POST /mail/send"] = "Recipients are read through the tenant filter, a foreign category id selects nothing.",
        ["POST /mail/test"] = Singleton,
        ["POST /member-categories"] = NoForeignIds,
        ["DELETE /notifications/read"] = OwnAccount,
        ["POST /notifications/read-all"] = OwnAccount,
        ["POST /receipt-categories"] = NoForeignIds,
        ["POST /receipts"] = NoForeignIds,
        ["POST /self-enrollment"] = Public,
        ["POST /self-enrollment/confirm"] = Public,
        ["POST /setup"] = Public,
        ["POST /users"] = NoForeignIds,
        ["PATCH /users/account"] = OwnAccount,
        ["POST /users/account/2fa/disable"] = OwnAccount,
        ["POST /users/account/2fa/enable"] = OwnAccount,
        ["POST /users/account/2fa/setup"] = OwnAccount,
        ["PUT /users/account/settings/{type}"] = OwnAccount,
        ["PUT /web-page-config"] = Singleton,
        ["PUT /web-page-config/appearance"] = Singleton
    };

    public static string Key(string method, string route)
    {
        return $"{method} {route}";
    }

    public static string Shape(string route)
    {
        return RouteParameter.Replace(route, "{}");
    }

    public static bool HasRouteParameter(string route)
    {
        return RouteParameter.IsMatch(route);
    }

    public static bool IsListSweep(EndpointDescriptor endpoint)
    {
        return endpoint.Method == "GET" && !HasRouteParameter(endpoint.Route);
    }

    public static bool HasForeignIdCase(EndpointDescriptor endpoint)
    {
        string shape = Shape(endpoint.Route);
        return ForeignIdCases.All.Any(c => c.Method == endpoint.Method && Shape(c.Path) == shape);
    }
}

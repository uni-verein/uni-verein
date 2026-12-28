using UniVerein.DAL.Entities.Enums;

namespace UniVerein.IntegrationTests.Infrastructure;

internal record EndpointDescriptor(string Method, string Route, bool AllowsAnonymous, IReadOnlyList<UserRole> AllowedRoles, string? RateLimitPolicy)
{
    public static readonly UserRole[] AllRoles = [UserRole.USER, UserRole.FINANCIAL_MANAGER, UserRole.ADMIN];

    public string Key => $"{Method} {Route}";

    public EndpointRule ToRule()
    {
        if (AllowsAnonymous)
            return new EndpointRule(EndpointAccess.Anonymous, RateLimitPolicy);

        foreach (EndpointAccess access in new[] { EndpointAccess.User, EndpointAccess.FinancialManager, EndpointAccess.Admin })
        {
            if (EndpointRule.AllowedRoles(access).ToHashSet().SetEquals(AllowedRoles))
                return new EndpointRule(access, RateLimitPolicy);
        }

        throw new NotSupportedException($"{Key} allows a combination of roles that {nameof(EndpointAccess)} does not know.");
    }
}

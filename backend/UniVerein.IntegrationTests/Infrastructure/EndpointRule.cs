using UniVerein.DAL.Entities.Enums;

namespace UniVerein.IntegrationTests.Infrastructure;

internal record EndpointRule(EndpointAccess Access, string? RateLimitPolicy = null)
{
    public bool Allows(UserRole? principal)
    {
        return Access == EndpointAccess.Anonymous || (principal != null && AllowedRoles(Access).Contains(principal.Value));
    }

    public static IReadOnlyList<UserRole> AllowedRoles(EndpointAccess access)
    {
        return access switch
        {
            EndpointAccess.Anonymous or EndpointAccess.User => [UserRole.USER, UserRole.FINANCIAL_MANAGER, UserRole.ADMIN],
            EndpointAccess.FinancialManager => [UserRole.FINANCIAL_MANAGER, UserRole.ADMIN],
            EndpointAccess.Admin => [UserRole.ADMIN],
            _ => throw new ArgumentOutOfRangeException(nameof(access), access, null)
        };
    }

    public string ToEntry(string key)
    {
        string rateLimit = RateLimitPolicy == null ? string.Empty : $", \"{RateLimitPolicy}\"";
        return $"{{ \"{key}\", new(EndpointAccess.{Access}{rateLimit}) }},";
    }
}

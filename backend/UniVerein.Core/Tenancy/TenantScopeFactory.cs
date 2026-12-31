using System;
using Microsoft.Extensions.DependencyInjection;

namespace UniVerein.Api.Tenancy;

public class TenantScopeFactory : ITenantScopeFactory
{
    private readonly IServiceScopeFactory _scopes;

    public TenantScopeFactory(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    public IServiceScope CreateScope(Guid tenantId)
    {
        return _scopes.CreateTenantScope(tenantId);
    }
}

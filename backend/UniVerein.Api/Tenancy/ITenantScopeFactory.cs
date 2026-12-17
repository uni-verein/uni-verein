using System;
using Microsoft.Extensions.DependencyInjection;

namespace UniVerein.Api.Tenancy;

public interface ITenantScopeFactory
{
    IServiceScope CreateScope(Guid tenantId);
}

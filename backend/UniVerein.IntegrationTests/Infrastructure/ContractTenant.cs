namespace UniVerein.IntegrationTests.Infrastructure;

internal record ContractTenant(Guid TenantId, Guid AdminId, string Host, string Name);

using System;

namespace UniVerein.Api.Tenancy;

public record TenantResolution(Guid TenantId, string? Host);

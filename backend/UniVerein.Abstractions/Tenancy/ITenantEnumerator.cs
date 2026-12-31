using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UniVerein.Api.Tenancy;

public interface ITenantEnumerator
{
    Task<IReadOnlyList<Guid>> GetTenantIdsAsync(CancellationToken cancellationToken = default);
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Tenancy;

public class DatabaseTenantEnumerator : ITenantEnumerator
{
    private readonly GlobalRepository _tenants;

    public DatabaseTenantEnumerator(GlobalRepository tenants)
    {
        _tenants = tenants;
    }

    public async Task<IReadOnlyList<Guid>> GetTenantIdsAsync(CancellationToken cancellationToken = default)
    {
        return await _tenants.Query<TenantEntity>()
            .Where(t => t.DeletedAt == null)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);
    }
}

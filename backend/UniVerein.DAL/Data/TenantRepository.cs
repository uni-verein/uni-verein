using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using UniVerein.DAL.Entities;

namespace UniVerein.DAL.Data;

public class TenantRepository
{
    private readonly AppDbContext _db;

    internal TenantRepository(AppDbContext db)
    {
        _db = db;
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _db.SaveChangesAsync(cancellationToken);
    }

    public Task<int> ForceSaveChangesAsync()
    {
        return _db.ForceSaveChangesAsync();
    }

    public Guid CurrentTenantId => _db.CurrentTenantId;

    public bool HasTransaction => _db.Database.CurrentTransaction != null;

    public Task<IDbContextTransaction> BeginTransactionAsync(IsolationLevel? isolationLevel = null, CancellationToken cancellationToken = default)
    {
        return isolationLevel == null
            ? _db.Database.BeginTransactionAsync(cancellationToken)
            : _db.Database.BeginTransactionAsync(isolationLevel.Value, cancellationToken);
    }

    public Task AcquireMemberRegistryLockAsync()
    {
        return _db.AcquireMemberRegistryLockAsync();
    }

    public Task AcquireTenantLockAsync(string name)
    {
        return _db.AcquireTenantLockAsync(name);
    }

    public void Detach<T>(T entity) where T : class, ITenantEntity, ITrackedEntity
    {
        _db.Entry(entity).State = EntityState.Detached;
    }

    public void ClearChangeTracker()
    {
        _db.ChangeTracker.Clear();
    }

    public IQueryable<T> Query<T>() where T : class, ITenantEntity, ITrackedEntity
    {
        Guid tenantId = _db.CurrentTenantId;
        return _db.Set<T>().Where(x => x.TenantId == tenantId);
    }

    public Task<T?> GetByIdAsync<T>(Guid id, CancellationToken cancellationToken = default) where T : class, ITenantEntity, ITrackedEntity
    {
        return Query<T>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public void Add<T>(T entity) where T : class, ITenantEntity, ITrackedEntity
    {
        _db.Set<T>().Add(entity);
    }

    public void AddRange<T>(IEnumerable<T> entities) where T : class, ITenantEntity, ITrackedEntity
    {
        _db.Set<T>().AddRange(entities);
    }

    public void Update<T>(T entity) where T : class, ITenantEntity, ITrackedEntity
    {
        _db.Set<T>().Update(entity);
    }

    public void Remove<T>(T entity) where T : class, ITenantEntity, ITrackedEntity
    {
        _db.Set<T>().Remove(entity);
    }

    public void RemoveRange<T>(IEnumerable<T> entities) where T : class, ITenantEntity, ITrackedEntity
    {
        _db.Set<T>().RemoveRange(entities);
    }
}

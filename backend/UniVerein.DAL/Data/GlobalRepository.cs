using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Entities;

namespace UniVerein.DAL.Data;

public class GlobalRepository
{
    private readonly AppDbContext _db;

    internal GlobalRepository(AppDbContext db)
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

    public void ClearChangeTracker()
    {
        _db.ChangeTracker.Clear();
    }

    public IQueryable<T> Query<T>() where T : class, ITrackedEntity, IGlobalEntity
    {
        return _db.Set<T>();
    }

    public Task<T?> GetByIdAsync<T>(Guid id, CancellationToken cancellationToken = default) where T : class, ITrackedEntity, IGlobalEntity
    {
        return Query<T>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public void Add<T>(T entity) where T : class, ITrackedEntity, IGlobalEntity
    {
        _db.Set<T>().Add(entity);
    }

    public void AddRange<T>(IEnumerable<T> entities) where T : class, ITrackedEntity, IGlobalEntity
    {
        _db.Set<T>().AddRange(entities);
    }

    public void Update<T>(T entity) where T : class, ITrackedEntity, IGlobalEntity
    {
        _db.Set<T>().Update(entity);
    }

    public void Remove<T>(T entity) where T : class, ITrackedEntity, IGlobalEntity
    {
        _db.Set<T>().Remove(entity);
    }

    public void RemoveRange<T>(IEnumerable<T> entities) where T : class, ITrackedEntity, IGlobalEntity
    {
        _db.Set<T>().RemoveRange(entities);
    }
}

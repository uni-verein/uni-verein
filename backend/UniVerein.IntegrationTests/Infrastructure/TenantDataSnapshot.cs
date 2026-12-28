using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.IntegrationTests.Infrastructure;

internal static class TenantDataSnapshot
{
    private static readonly MethodInfo ReadRows =
        typeof(TenantDataSnapshot).GetMethod(nameof(ReadRowsAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    public static async Task<Dictionary<string, string>> ReadAsync(AppDbContext db, Guid tenantId)
    {
        Dictionary<string, string> tables = [];
        foreach (Type type in db.Model.GetEntityTypes().Select(x => x.ClrType).Where(typeof(ITenantEntity).IsAssignableFrom))
            tables[type.Name] = await (Task<string>)ReadRows.MakeGenericMethod(type).Invoke(null, [db, tenantId])!;

        return tables;
    }

    private static async Task<string> ReadRowsAsync<T>(AppDbContext db, Guid tenantId) where T : class, ITenantEntity
    {
        List<T> rows = await db.Set<T>().IgnoreQueryFilters().AsNoTracking().Where(x => x.TenantId == tenantId).ToListAsync();
        IEnumerable<string> lines = rows.Select(row => string.Join('|', db.Entry(row).Properties
            .Select(p => $"{p.Metadata.Name}={JsonSerializer.Serialize(p.CurrentValue)}")));
        return string.Join('\n', lines.Order(StringComparer.Ordinal));
    }
}

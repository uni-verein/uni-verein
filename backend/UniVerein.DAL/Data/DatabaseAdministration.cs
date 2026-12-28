using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace UniVerein.DAL.Data;

public class DatabaseAdministration
{
    private const string NpgsqlProvider = "Npgsql.EntityFrameworkCore.PostgreSQL";

    private readonly AppDbContext _db;

    internal DatabaseAdministration(AppDbContext db)
    {
        _db = db;
    }

    public bool SuppressAutoTimestamps
    {
        get => _db.SuppressAutoTimestamps;
        set => _db.SuppressAutoTimestamps = value;
    }

    public void EnsureCreated()
    {
        _db.Database.EnsureCreated();
    }

    public void Migrate()
    {
        _db.Database.Migrate();
    }

    public Task MigrateAsync()
    {
        return _db.Database.MigrateAsync();
    }

    public string GenerateRowLevelSecurityScript(TenantRlsRoles? roles = null)
    {
        return TenantRlsScriptGenerator.Generate(_db.Model, roles);
    }

    public Task<RowLevelSecurityReport> VerifyRowLevelSecurityAsync(CancellationToken cancellationToken = default)
    {
        if (_db.Database.ProviderName != NpgsqlProvider)
            throw new InvalidOperationException("Row Level Security needs PostgreSQL.");

        return RowLevelSecurityVerifier.VerifyAsync(_db.Database.GetDbConnection(), _db.Model, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetPendingMigrationsAsync()
    {
        return (await _db.Database.GetPendingMigrationsAsync()).ToList();
    }

#pragma warning disable RS0030
    public async Task DeleteAllDataOfAllTenantsAsync()
    {
        List<string> tables = _db.Model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .OfType<string>()
            .Distinct()
            .ToList();

        if (_db.Database.ProviderName == NpgsqlProvider)
        {
            string list = string.Join(", ", tables.Select(t => $"\"{t}\""));
#pragma warning disable EF1002
            await _db.Database.ExecuteSqlRawAsync($"TRUNCATE TABLE {list} RESTART IDENTITY CASCADE");
#pragma warning restore EF1002
        }
        else
        {
            await _db.Database.OpenConnectionAsync();
            try
            {
                await _db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");
                foreach (string table in tables)
#pragma warning disable EF1002
                    await _db.Database.ExecuteSqlRawAsync($"DELETE FROM \"{table}\"");
#pragma warning restore EF1002
                await _db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON");
            }
            finally
            {
                await _db.Database.CloseConnectionAsync();
            }
        }
    }
#pragma warning restore RS0030
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Serilog;
using UniVerein.DAL.Data;

namespace UniVerein.Api.Persistence;

public class DatabaseMigrationRunner : ITenantMigrationRunner
{
    public const string AutoMigrateKey = "Database:AutoMigrate";

    private readonly DatabaseAdministration _database;
    private readonly IConfiguration _configuration;

    public DatabaseMigrationRunner(DatabaseAdministration database, IConfiguration configuration)
    {
        _database = database;
        _configuration = configuration;
    }

    public Task MigrateAfterRestoreAsync()
    {
        return _database.MigrateAsync();
    }

    public async Task MigrateAsync()
    {
        if (_configuration.GetValue(AutoMigrateKey, true))
        {
            await _database.MigrateAsync();
            Log.Information("Database migrations applied.");
            return;
        }

        IReadOnlyList<string> pending = await _database.GetPendingMigrationsAsync();
        if (pending.Count > 0)
            throw new InvalidOperationException(
                $"The database schema is not up to date and {AutoMigrateKey} is false. Pending migrations: {string.Join(", ", pending)}.");

        Log.Information("Database migrations are not applied ({AutoMigrateKey} is false), the schema is up to date.", AutoMigrateKey);
    }
}

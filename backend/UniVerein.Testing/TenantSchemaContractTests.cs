using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;
using Shouldly;
using UniVerein.DAL.Data;
using Xunit;

namespace UniVerein.Testing;

public abstract class TenantSchemaContractTests<TEntryPoint> : IClassFixture<RlsDatabaseFixture<TEntryPoint>>
    where TEntryPoint : class
{
    private const string TenantColumn = "tenant_id";

    private readonly RlsDatabaseFixture<TEntryPoint> _database;

    protected TenantSchemaContractTests(RlsDatabaseFixture<TEntryPoint> database)
    {
        _database = database;
    }

    [PostgresFact]
    public async Task EveryTenantTable_HasARequiredAndIndexedTenantColumnAndAPolicy()
    {
        // Arrange
        await using AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_database.OwnerConnection).Options, TimeProvider.System);
        IModel model = db.Model;
        string[] tables = TenantRlsScriptGenerator.TenantTables(model).ToArray();
        await using NpgsqlConnection connection = new(_database.OwnerConnection);
        await connection.OpenAsync();
        List<string> violations = [];

        // Act
        foreach (string table in tables)
        {
            if (!await ExistsAsync(connection,
                    "SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = @table AND column_name = @column AND is_nullable = 'NO'",
                    table))
                violations.Add($"{table} has no {TenantColumn} NOT NULL column");

            if (!await ExistsAsync(connection,
                    "SELECT 1 FROM pg_index i JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = i.indkey[0] WHERE i.indrelid = format('%I', @table)::regclass AND a.attname = @column",
                    table))
                violations.Add($"{table} has no index that starts with {TenantColumn}");

            if (!await ExistsAsync(connection,
                    "SELECT 1 FROM pg_policies p JOIN pg_class c ON c.relname = p.tablename WHERE p.schemaname = current_schema() AND p.tablename = @table AND p.policyname = @policy AND c.relrowsecurity",
                    table))
                violations.Add($"{table} has no active policy {TenantRlsScriptGenerator.PolicyName}");
        }

        // Assert
        tables.ShouldNotBeEmpty();
        violations.ShouldBeEmpty();
    }

    private static async Task<bool> ExistsAsync(NpgsqlConnection connection, string sql, string table)
    {
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("column", TenantColumn);
        command.Parameters.AddWithValue("policy", TenantRlsScriptGenerator.PolicyName.ToLowerInvariant());
        return await command.ExecuteScalarAsync() != null;
    }
}

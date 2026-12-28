using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Shouldly;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class CompositeKeyUpdatePathTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261221152708_AddAppearanceAndPasswordResetAndUserInvitations";
    private const string CompositeKeyMigration = "20261222202406_AddCompositeTenantForeignKeys";

    private readonly string _databaseName = $"uv_composite_{Guid.NewGuid():N}";
    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly Guid _tenantA = TenantEntity.DefaultId;
    private readonly Guid _tenantB = Guid.NewGuid();
    private string _connection = string.Empty;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        await ExecuteAsync(_serverConnection, $"CREATE DATABASE \"{_databaseName}\"");
        _connection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName, Pooling = false }.ToString();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(_serverConnection, $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)");
    }

    [PostgresFact]
    public async Task Update_KeepsTheExistingRowsAndAddsTheCompositeKeys()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        await InsertTenantsAsync();
        Guid categoryA = await InsertIncomeCategoryAsync(_tenantA);
        Guid categoryB = await InsertIncomeCategoryAsync(_tenantB);
        await InsertIncomeAsync(_tenantA, categoryA);
        await InsertIncomeAsync(_tenantA, null);
        await InsertIncomeAsync(_tenantB, categoryB);

        // Act
        Migrate();

        // Assert
        (await ScalarAsync<long>("SELECT count(*) FROM \"Incomes\"")).ShouldBe(3);
        (await ScalarAsync<long>("SELECT count(*) FROM \"Incomes\" WHERE category_id IS NULL")).ShouldBe(1);
        foreach (string constraint in new[]
                 {
                     "FK_Contributions_Members_tenant_id_member_id", "FK_Members_MemberCategories_tenant_id_member_category_id",
                     "FK_Receipts_ReceiptCategories_tenant_id_category_id", "FK_Incomes_IncomeCategories_tenant_id_category_id"
                 })
            (await ScalarAsync<long>($"SELECT count(*) FROM pg_constraint WHERE conname = '{constraint}' AND contype = 'f' AND array_length(conkey, 1) = 2"))
                .ShouldBe(1, constraint);
        (await ScalarAsync<long>("SELECT count(*) FROM pg_constraint WHERE conname = 'FK_Incomes_IncomeCategories_category_id'")).ShouldBe(0);
    }

    [PostgresFact]
    public async Task Update_WithARowThatPointsToAnotherTenant_StopsAndChangesNothing()
    {
        // Arrange
        MigrateTo(PreviousMigration);
        await InsertTenantsAsync();
        Guid categoryB = await InsertIncomeCategoryAsync(_tenantB);
        Guid crossing = await InsertIncomeAsync(_tenantA, categoryB);

        // Act
        Action migrate = Migrate;

        // Assert
        string message = migrate.ShouldThrow<PostgresException>().MessageText;
        message.ShouldContain("nothing was changed");
        message.ShouldContain($"Incomes {crossing}");
        message.ShouldContain(_tenantA.ToString());
        message.ShouldContain(_tenantB.ToString());
        (await ScalarAsync<long>($"SELECT count(*) FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '{CompositeKeyMigration}'")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM pg_constraint WHERE conname = 'FK_Incomes_IncomeCategories_category_id'")).ShouldBe(1);
    }

    [PostgresFact]
    public async Task AfterTheUpdate_TheDatabaseRefusesAChildWithAParentOfAnotherTenant()
    {
        // Arrange
        Migrate();
        await InsertTenantsAsync();
        Guid categoryB = await InsertIncomeCategoryAsync(_tenantB);

        // Act
        Func<Task> insertWithForeignParent = () => InsertIncomeAsync(_tenantA, categoryB);

        // Assert
        (await insertWithForeignParent.ShouldThrowAsync<PostgresException>()).SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    private AppDbContext CreateContext()
    {
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connection).Options, TimeProvider.System);
    }

    private void MigrateTo(string migration)
    {
        using AppDbContext db = CreateContext();
        db.GetService<IMigrator>().Migrate(migration);
    }

    private void Migrate()
    {
        using AppDbContext db = CreateContext();
        db.Database.Migrate();
    }

    private async Task InsertTenantsAsync()
    {
        await ExecuteAsync(_connection,
            $"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{_tenantA}', now(), 'A') ON CONFLICT (id) DO NOTHING; " +
            $"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{_tenantB}', now(), 'B')");
    }

    private async Task<Guid> InsertIncomeCategoryAsync(Guid tenantId)
    {
        Guid id = Guid.NewGuid();
        await ExecuteAsync(_connection,
            $"INSERT INTO \"IncomeCategories\" (id, created_at, name, tax_area, tenant_id) VALUES ('{id}', now(), 'Spenden', 'NON_PROFIT', '{tenantId}')");
        return id;
    }

    private async Task<Guid> InsertIncomeAsync(Guid tenantId, Guid? categoryId)
    {
        Guid id = Guid.NewGuid();
        string category = categoryId == null ? "NULL" : $"'{categoryId}'";
        await ExecuteAsync(_connection,
            "INSERT INTO \"Incomes\" (id, created_at, category_id, payer, amount, income_date, tenant_id) " +
            $"VALUES ('{id}', now(), {category}, 'Spender', 10, now(), '{tenantId}')");
        return id;
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using NpgsqlConnection connection = new(_connection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

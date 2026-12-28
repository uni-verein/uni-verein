using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class RowLevelSecurityTests : IAsyncLifetime
{
    private const string RolePassword = "rls-test-password";
    private const int IncomesPerTenant = 3;

    private readonly string _serverConnection = Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable) ?? string.Empty;
    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private readonly Guid _tenantA = TenantEntity.DefaultId;
    private readonly Guid _tenantB = Guid.NewGuid();
    private readonly Guid _adminA = Guid.NewGuid();
    private TenantRlsRoles _roles = new();
    private string _databaseName = string.Empty;
    private string _ownerConnection = string.Empty;
    private string _appConnection = string.Empty;
    private PostgresApplicationFactory? _ownerFactory;
    private PostgresApplicationFactory? _rlsFactory;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        _databaseName = $"uv_rls_{_suffix}";
        _roles = new TenantRlsRoles($"uv_app_{_suffix}", $"uv_migrator_{_suffix}", $"uv_worker_{_suffix}");
        await ExecuteAsync(_serverConnection, $"CREATE DATABASE \"{_databaseName}\"");
        _ownerConnection = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _databaseName, MaxPoolSize = 20 }.ToString();
        _appConnection = new NpgsqlConnectionStringBuilder(_serverConnection)
        { Database = _databaseName, Username = _roles.AppRole, Password = RolePassword, MaxPoolSize = 20 }.ToString();

        await using (AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_ownerConnection).Options, TimeProvider.System))
            await db.Database.MigrateAsync();

        await ExecuteAsync(_serverConnection, $"CREATE ROLE \"{_roles.AppRole}\" LOGIN PASSWORD '{RolePassword}'");
        await ExecuteAsync(_serverConnection, $"CREATE ROLE \"{_roles.MigratorRole}\" LOGIN PASSWORD '{RolePassword}'");
        await ExecuteAsync(_serverConnection, $"CREATE ROLE \"{_roles.WorkerRole}\" LOGIN BYPASSRLS PASSWORD '{RolePassword}'");

        _ownerFactory = new PostgresApplicationFactory(_ownerConnection);
        using (IServiceScope scope = _ownerFactory.Services.CreateScope())
            await ApplyScriptAsync(scope.ServiceProvider.GetRequiredService<DatabaseAdministration>());

        await ExecuteAsync(_ownerConnection, $"INSERT INTO \"Tenants\" (id, created_at, name) VALUES ('{_tenantB}', now(), 'Tenant B')");
        await SeedAsync(_tenantA);
        await SeedAsync(_tenantB);
        _rlsFactory = new PostgresApplicationFactory(_appConnection, rowLevelSecurity: true);
    }

    public async Task DisposeAsync()
    {
        if (_rlsFactory != null)
            await _rlsFactory.DisposeAsync();
        if (_ownerFactory != null)
            await _ownerFactory.DisposeAsync();

        if (string.IsNullOrWhiteSpace(_serverConnection))
            return;

        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(_serverConnection, $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)");
        foreach (string role in new[] { _roles.AppRole, _roles.MigratorRole, _roles.WorkerRole })
            await ExecuteAsync(_serverConnection, $"DROP OWNED BY \"{role}\"; DROP ROLE IF EXISTS \"{role}\"");
    }

    [PostgresFact]
    public async Task AQueryWithoutTheEfFilter_SeesOnlyTheRowsOfTheCurrentTenant()
    {
        // Act
        List<Guid> seenByA = await TenantIdsOfAllIncomesAsync(_tenantA);
        List<Guid> seenByB = await TenantIdsOfAllIncomesAsync(_tenantB);

        // Assert
        seenByA.Count.ShouldBe(IncomesPerTenant);
        seenByA.ShouldAllBe(id => id == _tenantA);
        seenByB.Count.ShouldBe(IncomesPerTenant);
        seenByB.ShouldAllBe(id => id == _tenantB);
    }

    [PostgresFact]
    public async Task WithoutTheTenantSetting_AQuerySeesNoRows()
    {
        // Act
        await using NpgsqlConnection connection = new(_appConnection);
        await connection.OpenAsync();
        long withoutSetting = await CountIncomesAsync(connection);
        await SetTenantAsync(connection, _tenantA.ToString());
        long withSetting = await CountIncomesAsync(connection);
        await SetTenantAsync(connection, string.Empty);
        long afterReset = await CountIncomesAsync(connection);

        // Assert
        withoutSetting.ShouldBe(0);
        withSetting.ShouldBe(IncomesPerTenant);
        afterReset.ShouldBe(0);
    }

    [PostgresFact]
    public async Task AWriteForAnotherTenant_IsRefusedByTheDatabaseEvenWithoutTheWriteGuard()
    {
        // Arrange
        await using NpgsqlConnection connection = new(_appConnection);
        await connection.OpenAsync();
        await SetTenantAsync(connection, _tenantA.ToString());

        // Act
        Func<Task> insertForB = () => ExecuteAsync(connection,
            $"INSERT INTO \"IncomeCategories\" (id, created_at, name, tax_area, tenant_id) VALUES ('{Guid.NewGuid()}', now(), 'Fremd', 'NON_PROFIT', '{_tenantB}')");
        long deletedOfB = await ExecuteCountAsync(connection, $"DELETE FROM \"Incomes\" WHERE tenant_id = '{_tenantB}'");
        long updatedOfA = await ExecuteCountAsync(connection, "UPDATE \"Incomes\" SET payer = 'geaendert'");

        // Assert
        (await insertForB.ShouldThrowAsync<PostgresException>()).SqlState.ShouldBe("42501");
        deletedOfB.ShouldBe(0);
        updatedOfA.ShouldBe(IncomesPerTenant);
    }

    [PostgresFact]
    public async Task AConnectionGivenBackToThePool_DoesNotKeepTheTenant()
    {
        // Arrange
        await TenantIdsOfAllIncomesAsync(_tenantA);

        // Act
        await using NpgsqlConnection connection = new(_appConnection);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new("SELECT coalesce(current_setting('app.tenant_id', true), '')", connection);
        string? remembered = (string?)await command.ExecuteScalarAsync();

        // Assert
        remembered.ShouldBeEmpty();
    }

    [PostgresFact]
    public async Task BackgroundWork_ForEachTenant_SeesOnlyItsOwnRows()
    {
        // Arrange
        Dictionary<Guid, int> counts = [];

        // Act
        await _rlsFactory!.Services.GetRequiredService<IServiceScopeFactory>().ForEachTenantAsync(async services =>
        {
            AppDbContext db = services.GetRequiredService<AppDbContext>();
            counts[services.GetRequiredService<TenantContext>().TenantId] =
                await db.Incomes.IgnoreQueryFilters().CountAsync();
        });

        // Assert
        counts[_tenantA].ShouldBe(IncomesPerTenant);
        counts[_tenantB].ShouldBe(IncomesPerTenant);
    }

    [PostgresFact]
    public async Task ARequestOfTheApplication_WorksWithTheRestrictedRole()
    {
        // Arrange
        IConfiguration configuration = _rlsFactory!.Services.GetRequiredService<IConfiguration>();
        string token = JwtTestHelper.CreateToken(configuration, _adminA, "admin-a", UserRole.ADMIN);
        HttpClient client = _rlsFactory.CreateClient().WithBearerToken(token);

        // Act
        HttpResponseMessage response = await client.GetAsync("/auth/me");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [PostgresFact]
    public async Task TheCheck_ReportsAMissingPolicyAndARoleThatBypassesTheRules()
    {
        // Act
        RowLevelSecurityReport secure = await VerifyAsync(_rlsFactory!);
        RowLevelSecurityReport asOwner = await VerifyAsync(_ownerFactory!);
        await ExecuteAsync(_ownerConnection, $"DROP POLICY {TenantRlsScriptGenerator.PolicyName} ON \"Receipts\"");
        RowLevelSecurityReport withoutPolicy = await VerifyAsync(_rlsFactory!);
        using (IServiceScope scope = _ownerFactory!.Services.CreateScope())
            await ApplyScriptAsync(scope.ServiceProvider.GetRequiredService<DatabaseAdministration>());
        RowLevelSecurityReport repaired = await VerifyAsync(_rlsFactory!);

        // Assert
        secure.Problems.ShouldBeEmpty();
        asOwner.IsSecure.ShouldBeFalse();
        asOwner.Problems.ShouldContain(p => p.Contains("superuser"));
        withoutPolicy.Problems.ShouldBe([$"The table Receipts has no policy {TenantRlsScriptGenerator.PolicyName}."]);
        repaired.IsSecure.ShouldBeTrue();
    }

    [PostgresFact]
    public async Task TheCheck_ReportsAMembershipInARoleThatIsNotRestricted()
    {
        // Arrange
        await ExecuteAsync(_serverConnection, $"GRANT \"{_roles.MigratorRole}\", \"{_roles.WorkerRole}\" TO \"{_roles.AppRole}\"");

        // Act
        RowLevelSecurityReport report = await VerifyAsync(_rlsFactory!);

        // Assert
        report.Problems.ShouldBe(
        [
            $"The role {_roles.AppRole} is a member of {_roles.MigratorRole}, which Row Level Security does not restrict.",
            $"The role {_roles.AppRole} is a member of {_roles.WorkerRole}, which Row Level Security does not restrict."
        ]);
    }

    private async Task<List<Guid>> TenantIdsOfAllIncomesAsync(Guid tenantId)
    {
        using IServiceScope scope = _rlsFactory!.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Incomes.IgnoreQueryFilters().Select(x => x.TenantId).ToListAsync();
    }

    private async Task SeedAsync(Guid tenantId)
    {
        using IServiceScope scope = _ownerFactory!.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
        IncomeCategoryEntity category = new() { Id = Guid.NewGuid(), Name = "Spenden" };
        repo.Add(category);
        for (int i = 0; i < IncomesPerTenant; i++)
            repo.Add(new IncomeEntity
            {
                Id = Guid.NewGuid(),
                CategoryId = category.Id,
                Payer = $"Spender {i}",
                Amount = 10 + i,
                IncomeDate = DateTime.UtcNow,
                Paid = DateTimeOffset.UtcNow,
                PaymentDate = DateTime.UtcNow
            });
        if (tenantId == _tenantA)
            repo.Add(new UserEntity
            {
                Id = _adminA,
                Username = "admin-a",
                PasswordHash = "hash",
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = UserRole.ADMIN
            });

        await repo.SaveChangesAsync();
    }

    private async Task ApplyScriptAsync(DatabaseAdministration administration)
    {
        await ExecuteAsync(_ownerConnection, administration.GenerateRowLevelSecurityScript(_roles));
    }

    private static async Task<RowLevelSecurityReport> VerifyAsync(PostgresApplicationFactory factory)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<DatabaseAdministration>().VerifyRowLevelSecurityAsync();
    }

    private static async Task<long> CountIncomesAsync(NpgsqlConnection connection)
    {
        await using NpgsqlCommand command = new("SELECT count(*) FROM \"Incomes\"", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static Task SetTenantAsync(NpgsqlConnection connection, string value)
    {
        return ExecuteAsync(connection, $"SELECT set_config('app.tenant_id', '{value}', false)");
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using NpgsqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, sql);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ExecuteCountAsync(NpgsqlConnection connection, string sql)
    {
        await using NpgsqlCommand command = new(sql, connection);
        return await command.ExecuteNonQueryAsync();
    }
}

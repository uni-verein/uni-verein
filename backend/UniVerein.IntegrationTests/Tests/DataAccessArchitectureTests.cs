using System.Reflection;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Design.Internal;
using Shouldly;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class DataAccessArchitectureTests
{
    private static readonly Assembly DalAssembly = typeof(AppDbContext).Assembly;
    private static readonly Type[] TenantEntitiesWithoutTracking = [typeof(UserClaimEntity)];

    [Fact]
    public void AppDbContext_ExposesNoPublicDbSet()
    {
        List<string> publicDbSets = typeof(AppDbContext)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(p => p.Name)
            .ToList();

        publicDbSets.ShouldBeEmpty();
    }

    [Fact]
    public void EveryEntityIsEitherTenantScopedOrGlobal()
    {
        List<Type> entityTypes = DalAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ITrackedEntity).IsAssignableFrom(t))
            .ToList();

        entityTypes.ShouldNotBeEmpty();

        foreach (Type entityType in entityTypes)
        {
            bool tenantScoped = typeof(ITenantEntity).IsAssignableFrom(entityType);
            bool global = typeof(IGlobalEntity).IsAssignableFrom(entityType);

            (tenantScoped ^ global).ShouldBeTrue($"{entityType.Name} must be either tenant scoped or marked as global.");
        }
    }

    [Fact]
    public void OnlyTenantsFirmwareVersionsAndTheKeyRingAreGlobal()
    {
        List<string> globalEntities = DalAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IGlobalEntity).IsAssignableFrom(t))
            .Select(t => t.Name)
            .Order()
            .ToList();

        globalEntities.ShouldBe([nameof(DataProtectionKeyEntity), nameof(FirmwareVersionEntity), nameof(TenantEntity)]);
        typeof(ITenantEntity).IsAssignableFrom(typeof(FirmwareVersionNotificationEntity)).ShouldBeTrue();
    }

    [Fact]
    public void EveryDbSetEntityIsReachableThroughTenantRepositoryOrGlobalRepository()
    {
        List<Type> dbSetEntities = typeof(AppDbContext)
            .GetProperties(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>))
            .Select(p => p.PropertyType.GetGenericArguments()[0])
            .ToList();

        dbSetEntities.ShouldNotBeEmpty();

        foreach (Type entityType in dbSetEntities)
            (typeof(ITenantEntity).IsAssignableFrom(entityType) || typeof(IGlobalEntity).IsAssignableFrom(entityType))
                .ShouldBeTrue($"{entityType.Name} cannot be reached through TenantRepository or GlobalRepository.");
    }

    [Fact]
    public void EveryEntityWithATenantIdColumnImplementsITenantEntity()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=model-check")
            .Options;
        using AppDbContext db = new(options, TimeProvider.System);

        List<string> withoutInterface = db.Model.GetEntityTypes()
            .Where(e => e.FindProperty("TenantId") != null)
            .Where(e => !typeof(ITenantEntity).IsAssignableFrom(e.ClrType))
            .Select(e => e.ClrType.Name)
            .ToList();

        withoutInterface.ShouldBeEmpty();
    }

    [Fact]
    public void EveryTenantEntityIsTracked()
    {
        List<Type> untracked = DalAssembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ITenantEntity).IsAssignableFrom(t))
            .Where(t => !typeof(ITrackedEntity).IsAssignableFrom(t))
            .Where(t => !TenantEntitiesWithoutTracking.Contains(t))
            .ToList();

        untracked.ShouldBeEmpty();
    }

    [Fact]
    public void ModelMatchesTheMigrationSnapshot()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=model-check")
            .Options;
        using AppDbContext db = new(options, TimeProvider.System);

        IMigrationsAssembly migrationsAssembly = db.GetService<IMigrationsAssembly>();
        IModel snapshotModel = migrationsAssembly.ModelSnapshot!.Model;
        if (snapshotModel is IMutableModel mutableModel)
            snapshotModel = mutableModel.FinalizeModel();
        snapshotModel = db.GetService<IModelRuntimeInitializer>().Initialize(snapshotModel);
        snapshotModel.GetEntityTypes().Count().ShouldBeGreaterThan(20);

        IReadOnlyList<MigrationOperation> differences = db.GetService<IMigrationsModelDiffer>()
            .GetDifferences(snapshotModel.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        differences.ShouldBeEmpty();
    }
}

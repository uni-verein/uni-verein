using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class ReferenceDataSeederTests : IntegrationTestBase
{
    public ReferenceDataSeederTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }

    private async Task InTenantAsync(Guid tenantId, Func<AppDbContext, Task> action)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task SeedAsync(AppDbContext db)
    {
        return new ReferenceDataSeeder().SeedAsync(new TenantRepository(db));
    }

    private async Task<ReferenceDataSnapshot> SnapshotAsync(Guid tenantId)
    {
        ReferenceDataSnapshot? snapshot = null;
        await InTenantAsync(tenantId, async db =>
        {
            List<MemberCategoryEntity> categories = await db.MemberCategories.ToListAsync();
            ReferenceDataService service = new(new TenantRepository(db));
            MemberCategoryEntity all = categories.Single(x => x.Category == "ALL");
            snapshot = new ReferenceDataSnapshot
            {
                CategoryKeys = categories.Select(x => x.Category).Order().ToList(),
                CategoryIds = categories.Select(x => x.Id).ToList(),
                StudentCategoryResolves = await service.GetStudentCategoryAsync() != null,
                AllCategoryResolves = await service.IsAllCategoryAsync(all.Id),
                DefaultPlanIds = await db.ContributionPlans.Where(x => x.IsDefault).Select(x => x.Id).ToListAsync(),
                IncomeCategoryCount = await db.IncomeCategories.CountAsync(),
                ReceiptCategoryCount = await db.ReceiptCategories.CountAsync()
            };
        });
        return snapshot!;
    }

    [Fact]
    public async Task Seed_InNewTenant_CreatesFiveCategoriesAndOneDefaultPlanWithOwnIds()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        List<Guid> defaultTenantCategoryIds = [];
        await WithDbContext(async db =>
            defaultTenantCategoryIds = await db.MemberCategories.Select(x => x.Id).ToListAsync());

        // Act
        await InTenantAsync(otherTenant, SeedAsync);

        // Assert
        await InTenantAsync(otherTenant, async db =>
        {
            List<MemberCategoryEntity> categories = await db.MemberCategories.ToListAsync();
            categories.Select(x => x.Category).OrderBy(x => x).ShouldBe(
                ["ALL", "ALUMNI", "BOARD_OF_DIRECTORS", "OTHER", "STUDENT"]);
            categories.Select(x => x.Id).ShouldNotContain(id => defaultTenantCategoryIds.Contains(id));

            ContributionPlanEntity plan = await db.ContributionPlans.SingleAsync();
            plan.IsDefault.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task SeedingEveryTenant_GivesEachTenantItsOwnSetOfReferenceData()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();

        // Act
        await Factory.Services.GetRequiredService<IServiceScopeFactory>().ForEachTenantAsync(async services =>
            await services.GetRequiredService<IReferenceDataSeeder>().SeedAsync(services.GetRequiredService<TenantRepository>()));

        // Assert
        ReferenceDataSnapshot first = await SnapshotAsync(TenantEntity.DefaultId);
        ReferenceDataSnapshot second = await SnapshotAsync(otherTenant);
        foreach (ReferenceDataSnapshot snapshot in new[] { first, second })
        {
            snapshot.CategoryKeys.ShouldBe(["ALL", "ALUMNI", "BOARD_OF_DIRECTORS", "OTHER", "STUDENT"]);
            snapshot.StudentCategoryResolves.ShouldBeTrue();
            snapshot.AllCategoryResolves.ShouldBeTrue();
            snapshot.DefaultPlanIds.Count.ShouldBe(1);
            snapshot.IncomeCategoryCount.ShouldBe(0);
            snapshot.ReceiptCategoryCount.ShouldBe(0);
        }

        first.CategoryIds.Intersect(second.CategoryIds).ShouldBeEmpty();
        first.DefaultPlanIds.Intersect(second.DefaultPlanIds).ShouldBeEmpty();
    }

    [Fact]
    public async Task Seed_CalledTwice_DoesNotCreateDuplicates()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await InTenantAsync(otherTenant, SeedAsync);

        // Act
        await InTenantAsync(otherTenant, SeedAsync);

        // Assert
        await InTenantAsync(otherTenant, async db =>
        {
            (await db.MemberCategories.CountAsync()).ShouldBe(5);
            (await db.ContributionPlans.CountAsync()).ShouldBe(1);
        });
    }

    [Fact]
    public async Task Seed_FindsExistingInstallationDataByKey_AndKeepsItsIds()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        Guid legacyStudentId = Guid.NewGuid();
        Guid legacyPlanId = Guid.NewGuid();
        await InTenantAsync(otherTenant, async db =>
        {
            db.MemberCategories.Add(new MemberCategoryEntity { Id = legacyStudentId, Category = "STUDENT", Name = "Student" });
            db.ContributionPlans.Add(new ContributionPlanEntity { Id = legacyPlanId, Name = "Legacy", Amount = 5, IsDefault = true });
            await db.SaveChangesAsync();
        });

        // Act
        await InTenantAsync(otherTenant, SeedAsync);

        // Assert
        await InTenantAsync(otherTenant, async db =>
        {
            (await db.MemberCategories.CountAsync(x => x.Category == "STUDENT")).ShouldBe(1);
            (await db.MemberCategories.CountAsync()).ShouldBe(5);
            (await db.ContributionPlans.SingleAsync()).Id.ShouldBe(legacyPlanId);
            ReferenceDataService service = new(new TenantRepository(db));
            (await service.GetStudentCategoryAsync())!.Id.ShouldBe(legacyStudentId);
            (await service.GetDefaultContributionPlanAsync())!.Id.ShouldBe(legacyPlanId);
        });
    }

    [Fact]
    public async Task Seed_DoesNotRecreateASoftDeletedCategory()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await InTenantAsync(otherTenant, SeedAsync);
        await InTenantAsync(otherTenant, async db =>
        {
            MemberCategoryEntity other = await db.MemberCategories.SingleAsync(x => x.Category == "OTHER");
            db.MemberCategories.Remove(other);
            await db.SaveChangesAsync();
        });

        // Act
        await InTenantAsync(otherTenant, SeedAsync);

        // Assert
        await InTenantAsync(otherTenant, async db =>
            (await db.MemberCategories.IgnoreQueryFilters(QueryFilter.SOFT_DELETE).CountAsync(x => x.Category == "OTHER")).ShouldBe(1));
    }

    [Fact]
    public async Task DefaultPlan_IsUniquePerTenant_ButEveryTenantMayHaveOne()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await WithDbContext(async db =>
        {
            db.ContributionPlans.Add(new ContributionPlanEntity { Name = "Default A", Amount = 1, IsDefault = true });
            await db.SaveChangesAsync();
        });

        // Act
        Func<Task> secondInSameTenant = () => WithDbContext(async db =>
        {
            db.ContributionPlans.Add(new ContributionPlanEntity { Name = "Default B", Amount = 2, IsDefault = true });
            await db.SaveChangesAsync();
        });
        Func<Task> firstInOtherTenant = () => InTenantAsync(otherTenant, async db =>
        {
            db.ContributionPlans.Add(new ContributionPlanEntity { Name = "Default C", Amount = 3, IsDefault = true });
            await db.SaveChangesAsync();
        });

        // Assert
        await Should.ThrowAsync<DbUpdateException>(secondInSameTenant);
        await Should.NotThrowAsync(firstInOtherTenant);
    }

    [Fact]
    public async Task ReferenceDataService_ResolvesTheAllCategoryByKeyPerTenant()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await InTenantAsync(otherTenant, SeedAsync);
        Guid otherAllId = Guid.Empty;
        Guid otherStudentId = Guid.Empty;
        await InTenantAsync(otherTenant, async db =>
        {
            otherAllId = (await db.MemberCategories.SingleAsync(x => x.Category == "ALL")).Id;
            otherStudentId = (await db.MemberCategories.SingleAsync(x => x.Category == "STUDENT")).Id;
        });

        // Act & Assert
        await InTenantAsync(otherTenant, async db =>
        {
            ReferenceDataService service = new(new TenantRepository(db));
            (await service.IsAllCategoryAsync(otherAllId)).ShouldBeTrue();
            (await service.IsAllCategoryAsync(otherStudentId)).ShouldBeFalse();
            (await service.IsAllCategoryAsync(Guid.Parse(TestCategoryIds.All))).ShouldBeFalse();
        });
        await WithDbContext(async db =>
        {
            ReferenceDataService service = new(new TenantRepository(db));
            (await service.IsAllCategoryAsync(Guid.Parse(TestCategoryIds.All))).ShouldBeTrue();
            (await service.IsAllCategoryAsync(otherAllId)).ShouldBeFalse();
        });
    }
}

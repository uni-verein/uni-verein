using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantRepositoryTests : IntegrationTestBase
{
    public TenantRepositoryTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }

    private async Task<Guid> CreateTenantWithCategoryAsync(string name)
    {
        Guid tenantId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Tenants.Add(new TenantEntity { Id = tenantId, Name = $"Tenant {tenantId}" });
            await db.SaveChangesAsync();
        });

        await InTenantAsync(tenantId, async (db, repo) =>
        {
            repo.Add(new MemberCategoryEntity { Category = name, Name = name });
            await db.SaveChangesAsync();
        });

        return tenantId;
    }

    private async Task InTenantAsync(Guid tenantId, Func<AppDbContext, TenantRepository, Task> action)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            scope.ServiceProvider.GetRequiredService<TenantRepository>());
    }

    [Fact]
    public async Task Query_OnlyReturnsRowsOfTheCurrentTenant()
    {
        Guid tenantA = await CreateTenantWithCategoryAsync("TENANT_A_ONLY");
        Guid tenantB = await CreateTenantWithCategoryAsync("TENANT_B_ONLY");

        await InTenantAsync(tenantA, async (_, repo) =>
        {
            List<string> categories = await repo.Query<MemberCategoryEntity>().Select(x => x.Category).ToListAsync();
            categories.ShouldContain("TENANT_A_ONLY");
            categories.ShouldNotContain("TENANT_B_ONLY");
        });
        await InTenantAsync(tenantB, async (_, repo) =>
        {
            List<string> categories = await repo.Query<MemberCategoryEntity>().Select(x => x.Category).ToListAsync();
            categories.ShouldContain("TENANT_B_ONLY");
            categories.ShouldNotContain("TENANT_A_ONLY");
        });
    }

    [Fact]
    public async Task Query_StaysScopedToTheTenantWhenAllQueryFiltersAreIgnored()
    {
        Guid tenantA = await CreateTenantWithCategoryAsync("IGNORE_A_ONLY");
        await CreateTenantWithCategoryAsync("IGNORE_B_ONLY");

        await InTenantAsync(tenantA, async (db, repo) =>
        {
            List<string> viaTenantRepository = await repo.Query<MemberCategoryEntity>().IgnoreQueryFilters().Select(x => x.Category).ToListAsync();
            viaTenantRepository.ShouldContain("IGNORE_A_ONLY");
            viaTenantRepository.ShouldNotContain("IGNORE_B_ONLY");

            List<string> viaDbSet = await db.MemberCategories.IgnoreQueryFilters().Select(x => x.Category).ToListAsync();
            viaDbSet.ShouldContain("IGNORE_B_ONLY");
        });
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullForARowOfAnotherTenant()
    {
        Guid tenantA = await CreateTenantWithCategoryAsync("BYID_A_ONLY");
        Guid tenantB = await CreateTenantWithCategoryAsync("BYID_B_ONLY");

        Guid idOfB = Guid.Empty;
        await InTenantAsync(tenantB, async (_, repo) =>
        {
            idOfB = (await repo.Query<MemberCategoryEntity>().SingleAsync(x => x.Category == "BYID_B_ONLY")).Id;
        });

        await InTenantAsync(tenantA, async (_, repo) =>
        {
            (await repo.GetByIdAsync<MemberCategoryEntity>(idOfB)).ShouldBeNull();
        });
        await InTenantAsync(tenantB, async (_, repo) =>
        {
            (await repo.GetByIdAsync<MemberCategoryEntity>(idOfB)).ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task Remove_SoftDeletesTheRowAndHidesItFromTheQuery()
    {
        Guid tenantId = await CreateTenantWithCategoryAsync("REMOVE_ME");

        await InTenantAsync(tenantId, async (db, repo) =>
        {
            MemberCategoryEntity category = await repo.Query<MemberCategoryEntity>().SingleAsync(x => x.Category == "REMOVE_ME");
            repo.Remove(category);
            await db.SaveChangesAsync();

            (await repo.Query<MemberCategoryEntity>().AnyAsync(x => x.Category == "REMOVE_ME")).ShouldBeFalse();
            (await repo.Query<MemberCategoryEntity>().IgnoreQueryFilters(QueryFilter.SOFT_DELETE).AnyAsync(x => x.Category == "REMOVE_ME")).ShouldBeTrue();
        });
    }

    [Fact]
    public async Task SaveChangesAsync_OfTheTenantRepository_PersistsTheNewRow()
    {
        Guid tenantId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Tenants.Add(new TenantEntity { Id = tenantId, Name = $"Tenant {tenantId}" });
            await db.SaveChangesAsync();
        });

        await InTenantAsync(tenantId, async (_, repo) =>
        {
            repo.Add(new MemberCategoryEntity { Category = "SAVED_BY_REPO", Name = "SAVED_BY_REPO" });
            (await repo.SaveChangesAsync()).ShouldBe(1);
        });

        await InTenantAsync(tenantId, async (_, repo) =>
        {
            MemberCategoryEntity saved = await repo.Query<MemberCategoryEntity>().SingleAsync(x => x.Category == "SAVED_BY_REPO");
            saved.TenantId.ShouldBe(tenantId);
        });
    }

    [Fact]
    public async Task SaveChangesAsync_OfTheGlobalRepository_AlsoSavesWhatTheTenantRepositoryAdded()
    {
        Guid tenantId = await CreateTenantWithCategoryAsync("FIRST");

        using (IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId))
        {
            TenantRepository repo = scope.ServiceProvider.GetRequiredService<TenantRepository>();
            GlobalRepository globalRepo = scope.ServiceProvider.GetRequiredService<GlobalRepository>();
            repo.Add(new MemberCategoryEntity { Category = "SECOND", Name = "SECOND" });

            (await globalRepo.SaveChangesAsync()).ShouldBe(1);
            (await repo.SaveChangesAsync()).ShouldBe(0);
        }

        await InTenantAsync(tenantId, async (_, repo) =>
            (await repo.Query<MemberCategoryEntity>().AnyAsync(x => x.Category == "SECOND")).ShouldBeTrue());
    }
}

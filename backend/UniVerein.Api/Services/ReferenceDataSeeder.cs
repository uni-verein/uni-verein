using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Services;

public class ReferenceDataSeeder : IReferenceDataSeeder
{
    public static readonly (string Key, string Name)[] DefaultMemberCategories =
    [
        (MemberCategoryKeys.Student, "STUDENT"),
        (MemberCategoryKeys.Alumni, "ALUMNI"),
        (MemberCategoryKeys.Other, "OTHER"),
        (MemberCategoryKeys.All, "ALL"),
        (MemberCategoryKeys.BoardOfDirectors, "BOARD_OF_DIRECTORS")
    ];

    public async Task SeedAsync(TenantRepository repo)
    {
        if (!await repo.Query<ContributionPlanEntity>().AnyAsync())
        {
            repo.Add(new ContributionPlanEntity
            {
                Name = "Default",
                Amount = 12,
                Interval = Interval.YEARLY,
                IsDefault = true
            });
            await repo.SaveChangesAsync();
            Log.Information("Seeding: Default contribution plan created for tenant {TenantId}.", repo.CurrentTenantId);
        }

        foreach ((string key, string name) in DefaultMemberCategories)
        {
            // Rows are found by key, never by id: installations that were created before this check keep their old ids,
            // and a soft-deleted category must not be created a second time.
            if (await repo.Query<MemberCategoryEntity>().IgnoreQueryFilters(QueryFilter.SOFT_DELETE).AnyAsync(x => x.Category == key))
                continue;

            repo.Add(new MemberCategoryEntity { Category = key, Name = name });
            await repo.SaveChangesAsync();
            Log.Information("Seeding: Default member category {CategoryName} created for tenant {TenantId}.", name, repo.CurrentTenantId);
        }
    }
}

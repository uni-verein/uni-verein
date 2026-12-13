using UniVerein.DAL.Data;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UniVerein.Api.ApiResults;
using System;
using UniVerein.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace UniVerein.Api.Services;

public class ReferenceDataService
{
    private readonly TenantRepository _repo;

    public ReferenceDataService(TenantRepository repo)
    {
        _repo = repo;
    }

    public async Task<List<MemberCategoryResult>> GetMemberCategoriesAsync()
    {
        return await _repo.Query<MemberCategoryEntity>().Select(c => new MemberCategoryResult()
        {
            Id = c.Id,
            Category = c.Category,
            Name = c.Name
        }).ToListAsync();
    }

    public async Task<List<ContributionPlanResult>> GetContributionPlansAsync()
    {
        return await _repo.Query<ContributionPlanEntity>().Select(c => new ContributionPlanResult()
        {
            Id = c.Id,
            Name = c.Name,
            Amount = c.Amount,
            Interval = c.Interval
        }).ToListAsync();
    }

    public async Task<bool> IsAllCategoryAsync(Guid categoryId)
    {
        return await _repo.Query<MemberCategoryEntity>().AnyAsync(c => c.Id == categoryId && c.Category == MemberCategoryKeys.All);
    }

    public async Task<MemberCategoryEntity?> GetStudentCategoryAsync()
    {
        return await _repo.Query<MemberCategoryEntity>()
            .Where(c => c.Category == MemberCategoryKeys.Student)
            .OrderBy(c => c.CreatedAt)
            .FirstOrDefaultAsync();
    }

    public async Task<ContributionPlanEntity?> GetDefaultContributionPlanAsync()
    {
        return await _repo.Query<ContributionPlanEntity>().FirstOrDefaultAsync(p => p.IsDefault);
    }
}

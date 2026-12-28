using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.DAL.Data;

namespace UniVerein.IntegrationTests.Infrastructure;

[ApiController]
[AllowAnonymous]
public class ContractLeakController : ControllerBase
{
    public const string Route = "/contract-leak";

    [HttpGet(Route)]
    public async Task<ActionResult<List<string>>> GetAsync()
    {
        AppDbContext db = HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        return await db.Members.IgnoreQueryFilters().Select(x => x.FirstName + " " + x.LastName).ToListAsync();
    }
}

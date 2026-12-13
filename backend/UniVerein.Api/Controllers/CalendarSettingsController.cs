using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults.Calendar;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Calendar;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Controllers;

[Authorize]
[ApiController]
[Route("calendar/settings")]
[EnableCors("AllowFrontend")]
public class CalendarSettingsController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly AuditService _auditService;

    public CalendarSettingsController(TenantRepository repo, AuditService auditService)
    {
        _repo = repo;
        _auditService = auditService;
    }

    // Readable for every user, so members can share the link of the public calendar.
    [HttpGet]
    public async Task<ActionResult<CalendarSettingsResult>> GetAsync()
    {
        return Ok(ToResult(await CalendarPublicService.GetSettingsAsync(_repo)));
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpPut]
    public async Task<ActionResult<CalendarSettingsResult>> UpdateAsync([FromBody] CalendarSettingsRequest request)
    {
        CalendarSettingsEntity? settings = await _repo.Query<CalendarSettingsEntity>().FirstOrDefaultAsync(s => s.DeletedAt == null);
        bool isNew = settings == null;
        if (settings == null)
        {
            settings = new CalendarSettingsEntity();
            _repo.Add(settings);
        }

        settings.PublicCalendarEnabled = request.PublicCalendarEnabled;
        settings.PublicCalendarTitle = request.PublicCalendarTitle?.Trim() ?? string.Empty;
        if (!request.RequireKey)
            settings.PublicCalendarKey = null;
        else if (request.RegenerateKey || string.IsNullOrEmpty(settings.PublicCalendarKey))
            settings.PublicCalendarKey = CalendarPublicService.NewKey();

        try
        {
            await _repo.SaveChangesAsync();
        }
        catch (DbUpdateException) when (isNew)
        {
            _repo.ClearChangeTracker();
            if (!await _repo.Query<CalendarSettingsEntity>().AnyAsync(s => s.DeletedAt == null))
                throw;

            return await UpdateAsync(request);
        }

        await _auditService.LogAsync(AuditLogActions.UPDATE, nameof(CalendarSettingsEntity), new
        {
            settings.PublicCalendarEnabled,
            RequireKey = settings.PublicCalendarKey != null,
            request.RegenerateKey
        });
        Log.Information($"CalendarSettingsController: UpdateAsync -> Public calendar enabled: {settings.PublicCalendarEnabled}.");

        return Ok(ToResult(settings));
    }

    private static CalendarSettingsResult ToResult(CalendarSettingsEntity settings)
    {
        return new CalendarSettingsResult
        {
            PublicCalendarEnabled = settings.PublicCalendarEnabled,
            PublicCalendarTitle = settings.PublicCalendarTitle,
            RequireKey = settings.PublicCalendarKey != null,
            PublicCalendarKey = settings.PublicCalendarKey
        };
    }
}

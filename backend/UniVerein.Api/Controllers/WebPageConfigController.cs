using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Extensions;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("web-page-config")]
public class WebPageConfigController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly IConfiguration _configuration;

    public WebPageConfigController(TenantRepository repo, IConfiguration configuration)
    {
        _repo = repo;
        _configuration = configuration;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<WebPageConfigResult>> GetAsync()
    {
        WebPageConfigEntity? webPageConfig = await _repo.Query<WebPageConfigEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);
        if (webPageConfig == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Web page config not found.",
                moreInfo: "Web page config not found. Web page config not configured."));

        WebPageConfigResult result = new()
        {
            Id = webPageConfig.Id,
            PageName = webPageConfig.PageName,
            Logo = webPageConfig.Logo,
            Demo = DemoMode.IsEnabled(_configuration)
        };

        return Ok(result);
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpPut]
    public async Task<ActionResult<WebPageConfigResult>> UpdateAsync([FromBody] WebPageConfigRequest request)
    {
        WebPageConfigEntity? webPageConfig = await _repo.Query<WebPageConfigEntity>().FirstOrDefaultAsync();
        bool isNew = webPageConfig == null;
        if (webPageConfig == null)
        {
            webPageConfig = new()
            {
                PageName = request.PageName,
                Logo = request.Logo
            };
            _repo.Add(webPageConfig);
        }
        else
        {
            webPageConfig.PageName = request.PageName;
            webPageConfig.Logo = request.Logo;
            webPageConfig.DeletedAt = null;
            _repo.Update(webPageConfig);
        }

        try
        {
            await _repo.SaveChangesAsync();
        }
        catch (DbUpdateException) when (isNew)
        {
            _repo.ClearChangeTracker();
            if (!await _repo.Query<WebPageConfigEntity>().AnyAsync())
                throw;

            return await UpdateAsync(request);
        }

        Log.Information("WebPageConfigController: UpdateAsync -> Web page config {ConfigId} updated by {ActorId}.",
            webPageConfig.Id, HttpContext.GetActorId());
        return Ok(new WebPageConfigResult()
        {
            Id = webPageConfig.Id,
            PageName = webPageConfig.PageName,
            Logo = webPageConfig.Logo,
            Demo = DemoMode.IsEnabled(_configuration)
        });
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAsync([FromRoute] Guid id)
    {
        WebPageConfigEntity? webPageConfig = await _repo.Query<WebPageConfigEntity>().FirstOrDefaultAsync(x => x.Id == id);
        if (webPageConfig == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Web page config not found.",
                moreInfo: $"Web page config with ID {id} not found."));

        EnrollFormSettingsEntity? enrollSettings = await _repo.Query<EnrollFormSettingsEntity>().FirstOrDefaultAsync();
        if (enrollSettings != null)
            enrollSettings.SelfEnrollmentEnabled = false;

        _repo.Remove(webPageConfig);
        await _repo.SaveChangesAsync();
        Log.Information("WebPageConfigController: DeleteAsync -> Web page config {ConfigId} deleted by {ActorId}.", id, HttpContext.GetActorId());
        return Ok();
    }

    [Authorize]
    [HttpGet("sidebar")]
    public async Task<ActionResult<SidebarResult>> GetSidebarSettingsAsync()
    {
        bool creditorConfig = await _repo.Query<CreditorConfigEntity>().AnyAsync(x => x.DeletedAt == null);
        bool mailConfig = await _repo.Query<MailSettingsEntity>().AnyAsync(x => x.DeletedAt == null);
        List<LinkResult> linkSettings = await _repo.Query<LinkSettingsEntity>().Where(x => x.DeletedAt == null).Select(y =>
            new LinkResult()
            {
                Link = y.Link,
                Name = y.Name,
                Icon = y.Icon
            }).ToListAsync();

        return Ok(new SidebarResult()
        {
            ShowSepa = creditorConfig,
            ShowMail = mailConfig,
            Links = linkSettings
        });
    }
}
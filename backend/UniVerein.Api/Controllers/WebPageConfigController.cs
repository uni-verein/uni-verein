using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Accounts;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("web-page-config")]
public class WebPageConfigController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly IEditionInfo _edition;
    private readonly IFeatureGate _featureGate;
    private readonly IPublicBaseUrlResolver _baseUrl;

    public WebPageConfigController(TenantRepository repo, IEditionInfo edition, IFeatureGate featureGate, IPublicBaseUrlResolver baseUrl)
    {
        _baseUrl = baseUrl;
        _repo = repo;
        _edition = edition;
        _featureGate = featureGate;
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

        return Ok(ToResult(webPageConfig));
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

        _baseUrl.CaptureIfMissing(webPageConfig, Request);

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
        return Ok(ToResult(webPageConfig));
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpPut("appearance")]
    public async Task<ActionResult<WebPageConfigResult>> UpdateAppearanceAsync([FromBody] AppearanceRequest request)
    {
        if ((request.PrimaryColor != null && !AppearanceLimits.IsHexColor(request.PrimaryColor))
            || (request.SidebarColor != null && !AppearanceLimits.IsHexColor(request.SidebarColor)))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Colors must be written as #rrggbb."));

        if (request.PrimaryColor != null && !ColorContrast.WhiteTextIsReadableOn(request.PrimaryColor))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "The main color is too light for white text. White text on it needs a contrast of at least 4.5:1."));

        if (request.SidebarColor != null && !ColorContrast.MenuTextIsReadableOn(request.SidebarColor))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "The sidebar color is a mid tone where neither light nor dark menu text reaches a contrast of 4.5:1."));

        WebPageConfigEntity? webPageConfig = await _repo.Query<WebPageConfigEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);
        if (webPageConfig == null)
            return UnprocessableEntity(new ApiResults.ErrorResults.UnprocessableEntityResult(
                errorCode: ApiErrorCodes.UNPROCESSABLE_ENTITY,
                errorMessage: "Club name required.",
                moreInfo: "The appearance can only be saved after the web page settings (club name) have been saved."));

        webPageConfig.PrimaryColor = request.PrimaryColor?.ToLowerInvariant();
        webPageConfig.SidebarColor = request.SidebarColor?.ToLowerInvariant();
        _repo.Update(webPageConfig);
        await _repo.SaveChangesAsync();

        Log.Information("WebPageConfigController: UpdateAppearanceAsync -> Appearance of web page config {ConfigId} updated by {ActorId}.",
            webPageConfig.Id, HttpContext.GetActorId());
        return Ok(ToResult(webPageConfig));
    }

    private WebPageConfigResult ToResult(WebPageConfigEntity webPageConfig)
    {
        return new WebPageConfigResult()
        {
            Id = webPageConfig.Id,
            PageName = webPageConfig.PageName,
            Logo = webPageConfig.Logo,
            PrimaryColor = webPageConfig.PrimaryColor,
            SidebarColor = webPageConfig.SidebarColor,
            Demo = _edition.Edition == Edition.DEMO,
            Capabilities = _featureGate.GetCapabilities()
        };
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

        webPageConfig.PrimaryColor = null;
        webPageConfig.SidebarColor = null;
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
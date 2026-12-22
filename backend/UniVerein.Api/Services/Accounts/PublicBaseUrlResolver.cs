using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Models.Enums;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public class PublicBaseUrlResolver : IPublicBaseUrlResolver
{
    private readonly TenantRepository _repo;
    private readonly IEditionInfo _edition;
    private readonly IHttpContextAccessor _accessor;

    public PublicBaseUrlResolver(TenantRepository repo, IEditionInfo edition, IHttpContextAccessor accessor)
    {
        _repo = repo;
        _edition = edition;
        _accessor = accessor;
    }

    public async Task<string?> ResolveAsync()
    {
        string? tenantHost = _accessor.HttpContext?.GetTenantResolution()?.Host;
        if (_edition.Edition == Edition.MANAGED && !string.IsNullOrWhiteSpace(tenantHost))
            return $"https://{tenantHost}";

        string? stored = await _repo.Query<WebPageConfigEntity>()
            .Where(x => x.DeletedAt == null)
            .Select(x => x.PublicBaseUrl)
            .FirstOrDefaultAsync();

        return string.IsNullOrWhiteSpace(stored) ? null : stored.Trim().TrimEnd('/');
    }

    public void CaptureIfMissing(WebPageConfigEntity config, HttpRequest request)
    {
        if (!string.IsNullOrWhiteSpace(config.PublicBaseUrl))
            return;

        string? tenantHost = request.HttpContext.GetTenantResolution()?.Host;
        string candidate = _edition.Edition == Edition.MANAGED && tenantHost != null
            ? $"https://{tenantHost}"
            : $"{request.Scheme}://{request.Host}";

        if (IsPlausibleBaseUrl(candidate))
            config.PublicBaseUrl = candidate;
    }

    private static bool IsPlausibleBaseUrl(string candidate)
    {
        return Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
               && string.IsNullOrEmpty(uri.UserInfo)
               && uri.AbsolutePath == "/"
               && string.IsNullOrEmpty(uri.Query);
    }
}

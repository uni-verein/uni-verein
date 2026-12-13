using System;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using UniVerein.Api.Models.Enums;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace UniVerein.Api.Services;

public class AuditService
{
    private readonly TenantRepository _repo;
    private readonly IHttpContextAccessor _http;

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public AuditService(TenantRepository repo, IHttpContextAccessor http)
    {
        _repo = repo;
        _http = http;
    }

    public async Task LogAsync(AuditLogActions action, string entity, object? data)
    {
        string? userIdClaim = _http.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out Guid userId))
            return;

        UserEntity? user = await _repo.Query<UserEntity>().FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null)
            return;

        _repo.Add(new AuditLogEntity()
        {
            UserId = user.Id,
            User = user,
            Action = action.ToString(),
            Entity = entity,
            Data = data is null ? string.Empty : JsonSerializer.Serialize(data, _jsonOptions),
        });

        await _repo.SaveChangesAsync();
    }
}
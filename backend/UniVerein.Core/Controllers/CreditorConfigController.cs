using System;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace UniVerein.Api.Controllers;

[Authorize(Roles = nameof(UserRole.ADMIN))]
[ApiController]
[Route("creditor-config")]
public class CreditorConfigController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly CryptoService _cryptoService;
    private readonly AuditService _auditService;

    public CreditorConfigController(TenantRepository repo, CryptoService cryptoService, AuditService auditService)
    {
        _repo = repo;
        _cryptoService = cryptoService;
        _auditService = auditService;
    }

    [HttpGet]
    public async Task<ActionResult<CreditorConfigResult>> GetAsync()
    {
        CreditorConfigEntity? creditorConfig = await _repo.Query<CreditorConfigEntity>().FirstOrDefaultAsync(x => x.DeletedAt == null);
        if (creditorConfig == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Creditor config not found.",
                moreInfo: $"Creditor config not found. Creditor config not configured."));

        CreditorConfigResult result = new()
        {
            Id = creditorConfig.Id,
            Name = creditorConfig.Name,
            Iban = _cryptoService.Decrypt(creditorConfig.Iban_Encrypted) ?? string.Empty,
            Bic = _cryptoService.Decrypt(creditorConfig.Bic_Encrypted) ?? string.Empty,
            CreditorId = creditorConfig.CreditorId,
            StreetNameAndNumber = creditorConfig.StreetNameAndNumber,
            PostCode = creditorConfig.PostCode,
            CityName = creditorConfig.CityName,
            CountryCode = creditorConfig.CountryCode,
            TaxNumber = creditorConfig.TaxNumber
        };

        return Ok(result);
    }

    [HttpPut]
    public async Task<ActionResult<CreditorConfigResult>> UpdateAsync([FromBody] CreditorConfigRequest request)
    {
        CreditorConfigEntity? creditorConfig = await _repo.Query<CreditorConfigEntity>().FirstOrDefaultAsync();
        bool isNew = creditorConfig == null;
        if (creditorConfig == null)
        {
            creditorConfig = new()
            {
                Name = request.Name,
                Iban_Encrypted = _cryptoService.Encrypt(request.Iban),
                Bic_Encrypted = _cryptoService.Encrypt(request.Bic),
                CreditorId = request.CreditorId,
                StreetNameAndNumber = request.StreetNameAndNumber,
                PostCode = request.PostCode,
                CityName = request.CityName,
                CountryCode = request.CountryCode,
                TaxNumber = NormalizeTaxNumber(request.TaxNumber)
            };
            _repo.Add(creditorConfig);
        }
        else
        {
            creditorConfig.Name = request.Name;
            creditorConfig.Iban_Encrypted = _cryptoService.Encrypt(request.Iban);
            creditorConfig.Bic_Encrypted = _cryptoService.Encrypt(request.Bic);
            creditorConfig.CreditorId = request.CreditorId;
            creditorConfig.StreetNameAndNumber = request.StreetNameAndNumber;
            creditorConfig.PostCode = request.PostCode;
            creditorConfig.CityName = request.CityName;
            creditorConfig.CountryCode = request.CountryCode;
            creditorConfig.TaxNumber = NormalizeTaxNumber(request.TaxNumber);
            creditorConfig.DeletedAt = null;
            _repo.Update(creditorConfig);
        }

        try
        {
            await _repo.SaveChangesAsync();
        }
        catch (DbUpdateException) when (isNew)
        {
            _repo.ClearChangeTracker();
            if (!await _repo.Query<CreditorConfigEntity>().AnyAsync())
                throw;

            return await UpdateAsync(request);
        }

        await _auditService.LogAsync(AuditLogActions.UPDATE, nameof(CreditorConfigEntity), new
        {
            CreditorConfigId = creditorConfig.Id,
            creditorConfig.Name,
            creditorConfig.CreditorId,
            creditorConfig.StreetNameAndNumber,
            creditorConfig.PostCode,
            creditorConfig.CityName,
            creditorConfig.CountryCode,
            creditorConfig.TaxNumber
        });
        Log.Information("CreditorConfigController: UpdateAsync -> Creditor config {CreditorConfigId} saved by {ActorId}.",
            creditorConfig.Id, HttpContext.GetActorId());

        CreditorConfigResult result = new()
        {
            Id = creditorConfig.Id,
            Name = creditorConfig.Name,
            Iban = _cryptoService.Decrypt(creditorConfig.Iban_Encrypted) ?? string.Empty,
            Bic = _cryptoService.Decrypt(creditorConfig.Bic_Encrypted) ?? string.Empty,
            CreditorId = creditorConfig.CreditorId,
            StreetNameAndNumber = creditorConfig.StreetNameAndNumber,
            PostCode = creditorConfig.PostCode,
            CityName = creditorConfig.CityName,
            CountryCode = creditorConfig.CountryCode,
            TaxNumber = creditorConfig.TaxNumber
        };
        return Ok(result);
    }

    [Authorize(Roles = nameof(UserRole.ADMIN))]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteAsync([FromRoute] Guid id)
    {
        CreditorConfigEntity? creditorConfig = await _repo.Query<CreditorConfigEntity>().FirstOrDefaultAsync(x => x.Id == id);
        if (creditorConfig == null)
            return NotFound(new ApiResults.ErrorResults.NotFoundResult(errorCode: ApiErrorCodes.RESOURCE_NOT_FOUND,
                errorMessage: "Creditor config not found.",
                moreInfo: $"Creditor config not found. Creditor config not configured."));

        _repo.Remove(creditorConfig);
        await _repo.SaveChangesAsync();
        await _auditService.LogAsync(AuditLogActions.SOFT_DELETE, nameof(CreditorConfigEntity),
            new { CreditorConfigId = id, creditorConfig.Name, creditorConfig.CreditorId });
        Log.Information("CreditorConfigController: DeleteAsync -> Creditor config {CreditorConfigId} deleted by {ActorId}.",
            id, HttpContext.GetActorId());
        return Ok();
    }

    private static string? NormalizeTaxNumber(string? taxNumber)
    {
        string? trimmed = taxNumber?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}

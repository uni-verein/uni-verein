using System;
using System.Data;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Editions;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("setup")]
[UnavailableInEdition(Edition.MANAGED)]
[EnableCors("AllowFrontend")]
public class SetupController : ControllerBase
{
    private readonly TenantRepository _repo;
    private readonly IConfiguration _configuration;
    private readonly UserAccountService _accounts;

    public SetupController(TenantRepository repo, IConfiguration configuration, UserAccountService accounts)
    {
        _repo = repo;
        _configuration = configuration;
        _accounts = accounts;
    }

    [AllowAnonymous]
    [EnableRateLimiting("setup-status")]
    [HttpGet("status")]
    public async Task<ActionResult<SetupStatusResult>> GetStatusAsync()
    {
        return Ok(new SetupStatusResult() { NeedsSetup = await NeedsSetupAsync() });
    }

    [AllowAnonymous]
    [EnableRateLimiting("setup")]
    [HttpPost]
    public async Task<ActionResult> SetupAsync([FromBody] SetupRequest request)
    {
        if (!await NeedsSetupAsync())
            return AlreadySetUp();

        string? configuredToken = _configuration["Setup:Token"];
        if (string.IsNullOrWhiteSpace(configuredToken))
        {
            Log.Warning("SetupController: SetupAsync -> Setup is locked because no setup token is configured.");
            return StatusCode(StatusCodes.Status403Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                moreInfo: "Setup token invalid."));
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Token),
                Encoding.UTF8.GetBytes(configuredToken)))
        {
            Log.Warning("SetupController: SetupAsync -> Setup token mismatch.");
            return StatusCode(StatusCodes.Status403Forbidden, new ApiResults.ErrorResults.ForbiddenRequestResult(
                moreInfo: "Setup token invalid."));
        }

        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Length > 50)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Username length must be greater than 0 or less 51 characters."));
        if (!UniVereinPasswordValidator.IsValid(request.Password))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: UniVereinPasswordValidator.Message));
        if (request.Email.Length > 50 || !MailAddress.TryCreate(request.Email, out _))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Email must be a valid address with less than 51 characters."));

        UserEntity? user;
        try
        {
            await using IDbContextTransaction transaction = await _repo.BeginTransactionAsync(IsolationLevel.Serializable);
            if (!await NeedsSetupAsync())
                return AlreadySetUp();

            (UserOperationResult created, user) = await _accounts.CreateAsync(request.Username, request.Email, request.Password, UserRole.ADMIN);
            if (created.Error is UserOperationError.DUPLICATE_USER_NAME or UserOperationError.DUPLICATE_EMAIL)
                return AlreadySetUp();

            if (!created.Succeeded)
                return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: created.Message));

            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            return AlreadySetUp();
        }

        Log.Information("SetupController: SetupAsync -> Initial admin user {UserId} created.", user!.Id);
        return NoContent();
    }

    private async Task<bool> NeedsSetupAsync()
    {
        return !await _repo.Query<UserEntity>().IgnoreQueryFilters(QueryFilter.SOFT_DELETE).AnyAsync();
    }

    private ActionResult AlreadySetUp()
    {
        return Conflict(new ApiResults.ErrorResults.ConflictResult(errorCode: ApiErrorCodes.CONFLICT_RESOURCE_ALREADY_EXISTS,
            errorMessage: "Setup already completed.",
            moreInfo: "The system already has users. Log in instead."));
    }
}

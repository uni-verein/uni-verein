using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Serilog;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Security;
using UniVerein.Api.Services.Accounts;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("auth")]
[EnableCors("AllowFrontend")]
public class PasswordResetController : ControllerBase
{
    private readonly PasswordResetService _reset;
    private readonly AccountTokenOptions _options;

    public PasswordResetController(PasswordResetService reset, AccountTokenOptions options)
    {
        _reset = reset;
        _options = options;
    }

    [AllowAnonymous]
    [EnableRateLimiting("setup-status")]
    [HttpGet("password-reset/status")]
    public async Task<ActionResult<PasswordResetStatusResult>> GetStatusAsync()
    {
        return Ok(new PasswordResetStatusResult { Available = await _reset.IsAvailableAsync() });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-password-reset")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPasswordAsync([FromBody] ForgotPasswordRequest request)
    {
        Stopwatch watch = Stopwatch.StartNew();
        try
        {
            await _reset.RequestAsync(request.Identifier);
        }
        catch (Exception ex)
        {
            Log.Error("PasswordResetController: ForgotPasswordAsync -> Request threw {ExceptionType}.", ex.GetType().Name);
        }

        TimeSpan remaining = _options.PasswordResetMinimumResponse - watch.Elapsed;
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining);

        return Accepted();
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-password-reset")]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPasswordAsync([FromBody] ResetPasswordRequest request)
    {
        if (!UniVereinPasswordValidator.IsValid(request.Password))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: UniVereinPasswordValidator.Message));

        AccountTokenResult result = await _reset.ResetAsync(request.UserId, request.Token, request.Password,
            HttpContext.GetClientIpAddress());

        return result.Outcome switch
        {
            AccountTokenOutcome.SUCCESS => NoContent(),
            AccountTokenOutcome.INVALID_PASSWORD => BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: UniVereinPasswordValidator.Message)),
            _ => UnprocessableEntity(new ApiResults.ErrorResults.UnprocessableEntityResult(
                errorCode: ApiErrorCodes.ACCOUNT_LINK_INVALID,
                errorMessage: "The link is invalid or has expired.",
                moreInfo: "Request a new link."))
        };
    }
}

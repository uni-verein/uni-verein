using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Security;
using UniVerein.Api.Services.Accounts;

namespace UniVerein.Api.Controllers;

[ApiController]
[Route("auth/invitation")]
[EnableCors("AllowFrontend")]
public class InvitationController : ControllerBase
{
    private readonly UserInvitationService _invitations;

    public InvitationController(UserInvitationService invitations)
    {
        _invitations = invitations;
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-password-reset")]
    [HttpPost("accept")]
    public async Task<ActionResult<AcceptInvitationResult>> AcceptAsync([FromBody] AcceptInvitationRequest request)
    {
        if (!UniVereinPasswordValidator.IsValid(request.Password))
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(moreInfo: UniVereinPasswordValidator.Message));

        if (string.IsNullOrWhiteSpace(request.Username) || request.Username.Trim().Length > UniVereinUserValidator.MaxUserNameLength)
            return BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Username length must be greater than 0 or less 51 characters."));

        AccountTokenResult result = await _invitations.AcceptAsync(request.UserId, request.Token, request.Username, request.Password);

        return result.Outcome switch
        {
            AccountTokenOutcome.SUCCESS => Ok(new AcceptInvitationResult { Username = result.User!.Username }),
            AccountTokenOutcome.DUPLICATE_USER_NAME => Conflict(new ApiResults.ErrorResults.ConflictResult(
                errorCode: ApiErrorCodes.CONFLICT_RESOURCE_ALREADY_EXISTS,
                errorMessage: "Username already exists.",
                moreInfo: "User with same name already exists. Try a other name.")),
            AccountTokenOutcome.INVALID_USER_NAME => BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: "Username length must be greater than 0 or less 51 characters.")),
            AccountTokenOutcome.INVALID_PASSWORD => BadRequest(new ApiResults.ErrorResults.BadRequestResult(
                moreInfo: UniVereinPasswordValidator.Message)),
            _ => UnprocessableEntity(new ApiResults.ErrorResults.UnprocessableEntityResult(
                errorCode: ApiErrorCodes.ACCOUNT_LINK_INVALID,
                errorMessage: "The invitation is invalid, expired or already used.",
                moreInfo: "Ask an administrator for a new invitation."))
        };
    }
}

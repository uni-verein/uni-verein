using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Services;

public record UserOperationResult(UserOperationError Error, string? Message = null)
{
    public static readonly UserOperationResult Success = new(UserOperationError.NONE);

    public bool Succeeded => Error == UserOperationError.NONE;
}

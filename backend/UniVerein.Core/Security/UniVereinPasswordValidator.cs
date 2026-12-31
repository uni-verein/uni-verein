using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class UniVereinPasswordValidator : IPasswordValidator<UserEntity>
{
    public const int MinLength = 12;
    public const int MaxLength = 128;
    public const string ErrorCode = "PasswordPolicy";
    public const string Message =
        "Password must be 12 to 128 characters long and contain an uppercase letter, a lowercase letter, a digit and a special character.";

    public Task<IdentityResult> ValidateAsync(UserManager<UserEntity> manager, UserEntity user, string? password)
    {
        return Task.FromResult(IsValid(password)
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError { Code = ErrorCode, Description = Message }));
    }

    public static bool IsValid(string? password)
    {
        return !string.IsNullOrEmpty(password)
               && password.Length is >= MinLength and <= MaxLength
               && password.Any(char.IsUpper)
               && password.Any(char.IsLower)
               && password.Any(char.IsDigit)
               && password.Any(c => !char.IsLetterOrDigit(c));
    }
}

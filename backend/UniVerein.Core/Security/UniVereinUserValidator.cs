using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class UniVereinUserValidator : IUserValidator<UserEntity>
{
    public const int MaxUserNameLength = 50;
    public const int MaxEmailLength = 50;

    public async Task<IdentityResult> ValidateAsync(UserManager<UserEntity> manager, UserEntity user)
    {
        List<IdentityError> errors = new();

        string userName = await manager.GetUserNameAsync(user) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(userName) || userName.Length > MaxUserNameLength)
        {
            errors.Add(new IdentityError
            {
                Code = "InvalidUserName",
                Description = "Username length must be greater than 0 or less 51 characters."
            });
        }
        else
        {
            UserEntity? owner = await manager.FindByNameAsync(userName);
            if (owner != null && owner.Id != user.Id)
                errors.Add(new IdentityError { Code = "DuplicateUserName", Description = "User with same name already exists. Try a other name." });
        }

        string? email = await manager.GetEmailAsync(user);
        if (!string.IsNullOrWhiteSpace(email))
        {
            if (email.Length > MaxEmailLength)
            {
                errors.Add(new IdentityError
                { Code = "InvalidEmail", Description = "Email length must be less 51 characters." });
            }
            else
            {
                UserEntity? owner = await manager.FindByEmailAsync(email);
                if (owner != null && owner.Id != user.Id)
                    errors.Add(new IdentityError { Code = "DuplicateEmail", Description = "User with same email already exists." });
            }
        }

        return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed(errors.ToArray());
    }
}

using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public record AccountTokenResult(AccountTokenOutcome Outcome, UserEntity? User = null)
{
    public bool Succeeded => Outcome == AccountTokenOutcome.SUCCESS;
}

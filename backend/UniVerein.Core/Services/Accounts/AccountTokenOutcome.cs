namespace UniVerein.Api.Services.Accounts;

public enum AccountTokenOutcome
{
    SUCCESS,
    INVALID_LINK,
    INVALID_PASSWORD,
    DUPLICATE_USER_NAME,
    INVALID_USER_NAME
}

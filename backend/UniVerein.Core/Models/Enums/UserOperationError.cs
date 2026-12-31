namespace UniVerein.Api.Models.Enums;

public enum UserOperationError
{
    NONE,
    INVALID_USER_NAME,
    INVALID_EMAIL,
    INVALID_PASSWORD,
    DUPLICATE_USER_NAME,
    DUPLICATE_EMAIL,
    OWN_ROLE_CHANGE,
    OWN_ACCOUNT_DELETION,
    LAST_ADMIN,
    FAILED
}

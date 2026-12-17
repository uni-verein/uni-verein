namespace UniVerein.Api.Models.Enums;

public enum UserOperationError
{
    None,
    InvalidUserName,
    InvalidEmail,
    InvalidPassword,
    DuplicateUserName,
    DuplicateEmail,
    OwnRoleChange,
    OwnAccountDeletion,
    LastAdmin,
    Failed
}

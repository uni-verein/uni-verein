namespace UniVerein.DAL.Identity;

public interface IUserDataProtector
{
    string Protect(string plainText);

    string? Unprotect(string? protectedValue);

    string HashRecoveryCode(string code);
}

using UniVerein.Api.Services;
using UniVerein.DAL.Identity;

namespace UniVerein.Api.Security;

public class CryptoUserDataProtector : IUserDataProtector
{
    private readonly CryptoService _crypto;

    public CryptoUserDataProtector(CryptoService crypto)
    {
        _crypto = crypto;
    }

    public string Protect(string plainText)
    {
        return _crypto.Encrypt(plainText);
    }

    public string? Unprotect(string? protectedValue)
    {
        return _crypto.Decrypt(protectedValue);
    }

    public string HashRecoveryCode(string code)
    {
        return _crypto.Hash(code.Replace("-", string.Empty));
    }
}

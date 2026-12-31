using Microsoft.AspNetCore.Identity;
using UniVerein.Api.Services;
using UniVerein.DAL.Identity;

namespace UniVerein.Api.Security;

public class UniVereinLookupNormalizer : ILookupNormalizer
{
    private readonly CryptoService _crypto;

    public UniVereinLookupNormalizer(CryptoService crypto)
    {
        _crypto = crypto;
    }

    public string? NormalizeName(string? name)
    {
        return UserNameNormalizer.Normalize(name);
    }

    public string? NormalizeEmail(string? email)
    {
        return string.IsNullOrWhiteSpace(email) ? null : _crypto.Hash(email.Trim());
    }
}

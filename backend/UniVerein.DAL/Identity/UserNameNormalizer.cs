namespace UniVerein.DAL.Identity;

public static class UserNameNormalizer
{
    public static string? Normalize(string? userName)
    {
        return string.IsNullOrWhiteSpace(userName) ? null : userName.ToUpperInvariant();
    }
}

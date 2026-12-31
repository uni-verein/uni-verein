using System.Text.RegularExpressions;

namespace UniVerein.Api.ApiRequests;

public static partial class AppearanceLimits
{
    public const string HexColorPattern = @"\A#[0-9a-fA-F]{6}\z";

    public static bool IsHexColor(string? value)
    {
        return value != null && HexColorRegex().IsMatch(value);
    }

    [GeneratedRegex(HexColorPattern)]
    private static partial Regex HexColorRegex();
}

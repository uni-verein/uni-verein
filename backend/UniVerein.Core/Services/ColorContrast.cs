using System;
using System.Globalization;

namespace UniVerein.Api.Services;

public static class ColorContrast
{
    public const double MinimumTextContrast = 4.5;

    private const string White = "#ffffff";
    private const string Ink = "#101c3b";

    public static double Ratio(string foregroundHex, string backgroundHex)
    {
        double a = RelativeLuminance(foregroundHex);
        double b = RelativeLuminance(backgroundHex);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    public static bool WhiteTextIsReadableOn(string backgroundHex)
    {
        return Ratio(White, backgroundHex) >= MinimumTextContrast;
    }

    public static bool MenuTextIsReadableOn(string backgroundHex)
    {
        return Math.Max(Ratio(White, backgroundHex), Ratio(Ink, backgroundHex)) >= MinimumTextContrast;
    }

    private static double RelativeLuminance(string hex)
    {
        double Channel(int start)
        {
            double value = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}

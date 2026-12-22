using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Editions;

public static class FeatureExtensions
{
    public static string ToCapabilityName(this Feature feature)
    {
        return feature.ToString();
    }
}

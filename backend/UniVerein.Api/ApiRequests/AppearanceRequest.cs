using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace UniVerein.Api.ApiRequests;

public class AppearanceRequest
{
    [RegularExpression(AppearanceLimits.HexColorPattern)]
    [JsonPropertyName("primaryColor")]
    public string? PrimaryColor { get; set; }

    [RegularExpression(AppearanceLimits.HexColorPattern)]
    [JsonPropertyName("sidebarColor")]
    public string? SidebarColor { get; set; }
}

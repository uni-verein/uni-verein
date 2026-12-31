using System.Text.Json.Serialization;

namespace UniVerein.Api.ApiResults;

public class AcceptInvitationResult
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;
}

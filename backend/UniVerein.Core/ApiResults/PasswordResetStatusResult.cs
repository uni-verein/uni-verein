using System.Text.Json.Serialization;

namespace UniVerein.Api.ApiResults;

public class PasswordResetStatusResult
{
    [JsonPropertyName("available")]
    public bool Available { get; set; }
}

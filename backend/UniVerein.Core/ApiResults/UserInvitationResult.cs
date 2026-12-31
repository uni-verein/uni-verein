using System;
using System.Text.Json.Serialization;

namespace UniVerein.Api.ApiResults;

public class UserInvitationResult
{
    public const string PENDING = "PENDING";
    public const string EXPIRED = "EXPIRED";

    [JsonPropertyName("status")]
    public string Status { get; set; } = PENDING;

    [JsonPropertyName("expiresAt")]
    public DateTimeOffset ExpiresAt { get; set; }

    [JsonPropertyName("mailSent")]
    public bool MailSent { get; set; }
}

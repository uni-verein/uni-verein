using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.ApiRequests;

public class UserRequest
{
    [JsonPropertyName("username")]
    public string? Username { get; set; }

    [Required(AllowEmptyStrings = true)]
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    [JsonPropertyName("invite")]
    public bool Invite { get; set; }

    [Required]
    [JsonPropertyName("role")]
    public required UserRole Role { get; set; }
}

using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using UniVerein.Api.Security;

namespace UniVerein.Api.ApiRequests;

public class AcceptInvitationRequest
{
    [Required]
    [JsonPropertyName("userId")]
    public Guid UserId { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(2048)]
    [JsonPropertyName("token")]
    public required string Token { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(UniVereinUserValidator.MaxUserNameLength)]
    [JsonPropertyName("username")]
    public required string Username { get; set; }

    [Required(AllowEmptyStrings = false)]
    [MaxLength(UniVereinPasswordValidator.MaxLength)]
    [JsonPropertyName("password")]
    public required string Password { get; set; }
}

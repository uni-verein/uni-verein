using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using UniVerein.Api.Services.Accounts;

namespace UniVerein.Api.ApiRequests;

public class ForgotPasswordRequest
{
    [Required(AllowEmptyStrings = false)]
    [MaxLength(PasswordResetService.MaxIdentifierLength)]
    [JsonPropertyName("identifier")]
    public required string Identifier { get; set; }
}

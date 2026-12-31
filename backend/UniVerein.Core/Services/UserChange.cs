using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Api.Services;

public record UserChange(string? UserName, string? Email, string? Password, UserRole? Role);

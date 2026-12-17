using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using UniVerein.Api.Security;
using UniVerein.DAL.Entities;

namespace UniVerein.IntegrationTests.Infrastructure;

public static class PasswordCheck
{
    private static readonly UniVereinPasswordHasher Hasher = new(new ConfigurationBuilder().Build());

    public static bool Verify(string password, string? hash)
    {
        return Hasher.VerifyHashedPassword(new UserEntity { PasswordHash = hash }, hash ?? string.Empty, password) != PasswordVerificationResult.Failed;
    }
}

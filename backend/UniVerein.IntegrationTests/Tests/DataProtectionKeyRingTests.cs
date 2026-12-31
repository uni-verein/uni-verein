using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class DataProtectionKeyRingTests : IntegrationTestBase
{
    public DataProtectionKeyRingTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    private async Task<UserEntity> CreateUserAsync()
    {
        (UserOperationResult result, UserEntity? user) = await GetService<UserAccountService>()
            .CreateAsync("ring-user", "ring@test.de", "Valid-Password-1", UserRole.USER);
        result.Succeeded.ShouldBeTrue(result.Message);
        return user!;
    }

    [Fact]
    public async Task KeyRing_IsPersistedInTheDatabaseAndEncryptedWithThePlatformKey()
    {
        // Arrange
        UserEntity user = await CreateUserAsync();

        // Act
        await GetService<UserManager<UserEntity>>().GeneratePasswordResetTokenAsync(user);

        // Assert
        await WithDbContext(async db =>
        {
            List<DataProtectionKeyEntity> keys = await db.DataProtectionKeys.ToListAsync();
            keys.ShouldNotBeEmpty();
            foreach (DataProtectionKeyEntity key in keys)
            {
                key.Xml.ShouldContain(nameof(PlatformKeyXmlDecryptor));
                key.Xml.ShouldNotContain("masterKey");
            }
        });
    }

    [Fact]
    public async Task Token_IsStillValidAfterTheApplicationRestarted()
    {
        // Arrange
        UserEntity user = await CreateUserAsync();
        string token = await GetService<UserManager<UserEntity>>().GeneratePasswordResetTokenAsync(user);
        using WebApplicationFactory<Program> restarted = Factory.WithWebHostBuilder(_ => { });

        // Act
        bool valid;
        using (IServiceScope scope = restarted.Services.CreateScope())
        {
            UserManager<UserEntity> users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
            UserEntity? found = await users.FindByIdAsync(user.Id.ToString());
            valid = await users.VerifyUserTokenAsync(found!, PasswordResetTokenProvider.ProviderName, "ResetPassword", token);
        }

        // Assert
        valid.ShouldBeTrue();
    }

    [Fact]
    public async Task Token_IsStillValidWithKeysStoredBeforeTheCoreWasMovedOutOfTheHost()
    {
        // Arrange
        UserEntity user = await CreateUserAsync();
        string token = await GetService<UserManager<UserEntity>>().GeneratePasswordResetTokenAsync(user);
        await WithDbContext(async db =>
        {
            foreach (DataProtectionKeyEntity key in await db.DataProtectionKeys.ToListAsync())
                key.Xml = key.Xml.Replace("PlatformKeyXmlDecryptor, UniVerein.Core,", "PlatformKeyXmlDecryptor, UniVerein.Api,");
            await db.SaveChangesAsync();
        });
        await WithDbContext(async db =>
            (await db.DataProtectionKeys.ToListAsync()).ShouldAllBe(x => x.Xml.Contains("PlatformKeyXmlDecryptor, UniVerein.Api,")));
        using WebApplicationFactory<Program> updated = Factory.WithWebHostBuilder(_ => { });

        // Act
        bool valid;
        using (IServiceScope scope = updated.Services.CreateScope())
        {
            UserManager<UserEntity> users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
            UserEntity? found = await users.FindByIdAsync(user.Id.ToString());
            valid = await users.VerifyUserTokenAsync(found!, PasswordResetTokenProvider.ProviderName, "ResetPassword", token);
        }

        // Assert
        valid.ShouldBeTrue();
    }

    [Fact]
    public async Task Token_CannotBeVerifiedByAnApplicationWithAnotherPlatformKey()
    {
        // Arrange
        UserEntity user = await CreateUserAsync();
        string token = await GetService<UserManager<UserEntity>>().GeneratePasswordResetTokenAsync(user);
        using WebApplicationFactory<Program> otherKey = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CRYPTO_KEY"] = Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 7)).ToArray())
            })));

        // Act
        bool valid;
        try
        {
            using IServiceScope scope = otherKey.Services.CreateScope();
            UserManager<UserEntity> users = scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>();
            UserEntity? found = await users.FindByIdAsync(user.Id.ToString());
            valid = await users.VerifyUserTokenAsync(found!, PasswordResetTokenProvider.ProviderName, "ResetPassword", token);
        }
        catch (Exception)
        {
            valid = false;
        }

        // Assert
        valid.ShouldBeFalse();
    }

    [Fact]
    public async Task PasswordResetToken_IsNotValidAsInvitationToken()
    {
        // Arrange
        UserEntity user = await CreateUserAsync();
        UserManager<UserEntity> users = GetService<UserManager<UserEntity>>();
        string token = await users.GeneratePasswordResetTokenAsync(user);

        // Act
        bool asInvitation = await users.VerifyUserTokenAsync(user, UserInvitationTokenProvider.ProviderName, UserInvitationTokenProvider.Purpose, token);

        // Assert
        asInvitation.ShouldBeFalse();
    }
}

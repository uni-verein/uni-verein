using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class KeyProviderTests : IntegrationTestBase
{
    private const string Key = "q1vS3HsULznptaiT2P7UeecvyrXEGBctp07Wnc/Rb70=";
    private const string JwtKey = "TestSecretKey_MustBe32CharsOrLonger!!";

    public KeyProviderTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public void ConfigurationKeyProvider_ReadsTheKeysTheWayTheOldVersionDid()
    {
        // Arrange
        ConfigurationKeyProvider provider = new(Configuration(("CRYPTO_KEY", Key), ("HMAC_KEY", Key), ("Jwt:Key", JwtKey)));

        // Assert
        provider.GetEncryptionKey().ShouldBe(Convert.FromBase64String(Key));
        provider.GetHmacKey().ShouldBe(Convert.FromBase64String(Key));
        provider.GetJwtSigningKey(TenantEntity.DefaultId).ShouldBe(Encoding.UTF8.GetBytes(JwtKey));
    }

    [Theory]
    [InlineData(null, Key)]
    [InlineData(Key, null)]
    [InlineData("", Key)]
    [InlineData(Key, "  ")]
    public void ConfigurationKeyProvider_WithoutBothCryptoKeys_Throws(string? crypto, string? hmac)
    {
        // Arrange
        ConfigurationKeyProvider provider = new(Configuration(("CRYPTO_KEY", crypto), ("HMAC_KEY", hmac)));

        // Act
        Action encryption = () => provider.GetEncryptionKey();
        Action signing = () => provider.GetHmacKey();

        // Assert
        encryption.ShouldThrow<ArgumentException>().Message.ShouldBe("The configuration HMAC_KEY and CRYPTO_KEY are required.");
        signing.ShouldThrow<ArgumentException>().Message.ShouldBe("The configuration HMAC_KEY and CRYPTO_KEY are required.");
    }

    [Fact]
    public void ConfigurationKeyProvider_WithoutJwtKey_Throws()
    {
        ConfigurationKeyProvider provider = new(Configuration());

        Action act = () => provider.GetJwtSigningKey(TenantEntity.DefaultId);

        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("Jwt:Key");
    }

    [Fact]
    public void CryptoService_KeepsTheHashesOfTheOldVersion()
    {
        CryptoService crypto = new(Configuration(("CRYPTO_KEY", Key), ("HMAC_KEY", Key)));

        crypto.Hash("DE89 3704 0044 0532 0130 00").ShouldBe("5Ra5WB98Q2dhp0WE0+bn1wkZh+64SrQQhyIxUG92N80=");
        crypto.Hash("de89370400440532013000").ShouldBe("5Ra5WB98Q2dhp0WE0+bn1wkZh+64SrQQhyIxUG92N80=");
    }

    [Fact]
    public void CryptoService_DecryptsDataOfTheOldVersion()
    {
        CryptoService crypto = new(Configuration(("CRYPTO_KEY", Key), ("HMAC_KEY", Key)));

        crypto.Decrypt("AAECAwQFBgcICQoLDA0OD/LKHexLUFY5ubDewLrbQvI=").ShouldBe("Max Mustermann");
    }

    [Fact]
    public void CryptoService_BuiltFromAProvider_EncryptsAndDecrypts()
    {
        CryptoService crypto = new CryptoService((IKeyProvider)new ConfigurationKeyProvider(Configuration(("CRYPTO_KEY", Key), ("HMAC_KEY", Key))));

        crypto.Decrypt(crypto.Encrypt("Max Mustermann")).ShouldBe("Max Mustermann");
    }

    [Fact]
    public void TheContainer_ResolvesTheServicesThatReadKeys()
    {
        ScopedServices.GetRequiredService<IKeyProvider>().ShouldBeOfType<ConfigurationKeyProvider>();
        ScopedServices.GetRequiredService<CryptoService>().ShouldNotBeNull();
        ScopedServices.GetRequiredService<JwtService>().ShouldNotBeNull();
        ScopedServices.GetRequiredService<TwoFactorService>().ShouldNotBeNull();
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value))
            .Build();
    }
}

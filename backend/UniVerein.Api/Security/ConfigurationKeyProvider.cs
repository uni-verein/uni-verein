using System;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace UniVerein.Api.Security;

public class ConfigurationKeyProvider : IKeyProvider
{
    private readonly IConfiguration _configuration;

    public ConfigurationKeyProvider(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public byte[] GetEncryptionKey()
    {
        return ReadCryptoKey("CRYPTO_KEY");
    }

    public byte[] GetHmacKey()
    {
        return ReadCryptoKey("HMAC_KEY");
    }

    public byte[] GetJwtSigningKey()
    {
        string? key = _configuration["Jwt:Key"];
        if (string.IsNullOrEmpty(key))
            throw new InvalidOperationException("The configuration Jwt:Key is required.");

        return Encoding.UTF8.GetBytes(key);
    }

    private byte[] ReadCryptoKey(string name)
    {
        if (string.IsNullOrWhiteSpace(_configuration["HMAC_KEY"]) || string.IsNullOrWhiteSpace(_configuration["CRYPTO_KEY"]))
            throw new ArgumentException("The configuration HMAC_KEY and CRYPTO_KEY are required.");

        return Convert.FromBase64String(_configuration[name]!);
    }
}

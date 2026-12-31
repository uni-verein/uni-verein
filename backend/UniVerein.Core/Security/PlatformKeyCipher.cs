using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace UniVerein.Api.Security;

public static class PlatformKeyCipher
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int DerivedKeySize = 32;
    private static readonly byte[] KeyContext = "uni-verein/data-protection-key-ring/v1"u8.ToArray();

    public static string Encrypt(IKeyProvider keys, string plaintext)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] data = Encoding.UTF8.GetBytes(plaintext);
        byte[] cipher = new byte[data.Length];
        byte[] tag = new byte[TagSize];

        using AesGcm aes = new(DeriveKey(keys), TagSize);
        aes.Encrypt(nonce, data, cipher, tag);

        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    public static string Decrypt(IKeyProvider keys, string encrypted)
    {
        byte[] full = Convert.FromBase64String(encrypted);
        if (full.Length < NonceSize + TagSize)
            throw new CryptographicException("The encrypted key ring entry is too short.");

        byte[] nonce = full[..NonceSize];
        byte[] tag = full[NonceSize..(NonceSize + TagSize)];
        byte[] cipher = full[(NonceSize + TagSize)..];
        byte[] data = new byte[cipher.Length];

        using AesGcm aes = new(DeriveKey(keys), TagSize);
        aes.Decrypt(nonce, cipher, tag, data);

        return Encoding.UTF8.GetString(data);
    }

    private static byte[] DeriveKey(IKeyProvider keys)
    {
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, keys.GetEncryptionKey(), DerivedKeySize, info: KeyContext);
    }
}

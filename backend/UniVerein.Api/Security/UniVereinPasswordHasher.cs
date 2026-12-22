using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Konscious.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class UniVereinPasswordHasher : IPasswordHasher<UserEntity>
{
    public const int DefaultMaxConcurrency = 4;
    public const int DefaultQueueTimeoutSeconds = 5;

    private const int MaxStoredMemory = 262144;
    private const int MaxStoredIterations = 10;
    private const int MaxStoredParallelism = 4;

    private const string Prefix = "$argon2id$";
    private const int Version = 19;
    private const int DefaultMemorySize = 65536;
    private const int DefaultIterations = 5;
    private const int DefaultParallelism = 2;
    private const int SaltLength = 16;
    private const int HashLength = 32;
    private const int LegacyLength = SaltLength + HashLength;

    private readonly int _memorySize;
    private readonly int _iterations;
    private readonly int _parallelism;
    private readonly SemaphoreSlim _concurrency;
    private readonly TimeSpan _queueTimeout;
    private readonly Lazy<string> _dummyHash;

    public UniVereinPasswordHasher(IConfiguration configuration)
    {
        int limit = configuration.GetValue("Security:PasswordHashing:MaxConcurrency", DefaultMaxConcurrency);
        int timeoutSeconds = configuration.GetValue("Security:PasswordHashing:QueueTimeoutSeconds", DefaultQueueTimeoutSeconds);
        _memorySize = Math.Clamp(configuration.GetValue("Security:PasswordHashing:MemorySizeKiB", DefaultMemorySize), 8, MaxStoredMemory);
        _iterations = Math.Clamp(configuration.GetValue("Security:PasswordHashing:Iterations", DefaultIterations), 1, MaxStoredIterations);
        _parallelism = Math.Clamp(configuration.GetValue("Security:PasswordHashing:Parallelism", DefaultParallelism), 1, MaxStoredParallelism);
        _concurrency = new SemaphoreSlim(Math.Clamp(limit, 1, 64));
        _queueTimeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 60));
        _dummyHash = new Lazy<string>(() => HashPassword(new UserEntity(), Guid.NewGuid().ToString()),
            LazyThreadSafetyMode.PublicationOnly);
    }

    public void VerifyDummy(string? password)
    {
        VerifyHashedPassword(new UserEntity(), _dummyHash.Value, password ?? string.Empty);
    }

    public string HashPassword(UserEntity user, string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);

        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = ComputeHash(password, salt, _memorySize, _iterations, _parallelism, HashLength);

        return string.Create(CultureInfo.InvariantCulture,
            $"{Prefix}v={Version}$m={_memorySize},t={_iterations},p={_parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}");
    }

    public PasswordVerificationResult VerifyHashedPassword(UserEntity user, string hashedPassword, string providedPassword)
    {
        if (string.IsNullOrEmpty(hashedPassword) || string.IsNullOrEmpty(providedPassword))
            return PasswordVerificationResult.Failed;

        try
        {
            return hashedPassword.StartsWith(Prefix, StringComparison.Ordinal)
                ? VerifyCurrent(hashedPassword, providedPassword)
                : VerifyLegacy(hashedPassword, providedPassword);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            return PasswordVerificationResult.Failed;
        }
    }

    public static bool IsLegacyFormat(string? hashedPassword)
    {
        return !string.IsNullOrEmpty(hashedPassword) && !hashedPassword.StartsWith(Prefix, StringComparison.Ordinal);
    }

    private PasswordVerificationResult VerifyLegacy(string hashedPassword, string providedPassword)
    {
        byte[] stored = Convert.FromBase64String(hashedPassword);
        if (stored.Length != LegacyLength)
            return PasswordVerificationResult.Failed;

        byte[] hash = ComputeHash(providedPassword, stored[..SaltLength], DefaultMemorySize, DefaultIterations, DefaultParallelism, HashLength);
        return CryptographicOperations.FixedTimeEquals(stored.AsSpan(SaltLength), hash)
            ? PasswordVerificationResult.SuccessRehashNeeded
            : PasswordVerificationResult.Failed;
    }

    private PasswordVerificationResult VerifyCurrent(string hashedPassword, string providedPassword)
    {
        string[] parts = hashedPassword.Split('$');
        if (parts.Length != 6 || parts[2] != $"v={Version}")
            return PasswordVerificationResult.Failed;

        string[] settings = parts[3].Split(',');
        if (settings.Length != 3 || !TryReadSetting(settings[0], "m", out int memory) ||
            !TryReadSetting(settings[1], "t", out int iterations) || !TryReadSetting(settings[2], "p", out int parallelism))
            return PasswordVerificationResult.Failed;

        if (memory is < 8 or > MaxStoredMemory || iterations is < 1 or > MaxStoredIterations ||
            parallelism is < 1 or > MaxStoredParallelism)
            return PasswordVerificationResult.Failed;

        byte[] salt = FromUnpaddedBase64(parts[4]);
        byte[] stored = FromUnpaddedBase64(parts[5]);
        if (salt.Length < 8 || stored.Length < 16)
            return PasswordVerificationResult.Failed;

        byte[] hash = ComputeHash(providedPassword, salt, memory, iterations, parallelism, stored.Length);
        if (!CryptographicOperations.FixedTimeEquals(stored, hash))
            return PasswordVerificationResult.Failed;

        bool current = memory == _memorySize && iterations == _iterations && parallelism == _parallelism &&
                       salt.Length == SaltLength && stored.Length == HashLength;
        return current ? PasswordVerificationResult.Success : PasswordVerificationResult.SuccessRehashNeeded;
    }

    private static bool TryReadSetting(string setting, string key, out int value)
    {
        value = 0;
        return setting.StartsWith(key + "=", StringComparison.Ordinal) &&
               int.TryParse(setting.AsSpan(key.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static byte[] FromUnpaddedBase64(string value)
    {
        return Convert.FromBase64String(value.PadRight(value.Length + (4 - value.Length % 4) % 4, '='));
    }

    private byte[] ComputeHash(string password, byte[] salt, int memory, int iterations, int parallelism, int length)
    {
        if (!_concurrency.Wait(_queueTimeout))
            throw new PasswordHashingBusyException();

        try
        {
            using Argon2id argon2 = new(Encoding.UTF8.GetBytes(password))
            {
                Salt = salt,
                DegreeOfParallelism = parallelism,
                Iterations = iterations,
                MemorySize = memory
            };
            return argon2.GetBytes(length);
        }
        finally
        {
            _concurrency.Release();
        }
    }
}

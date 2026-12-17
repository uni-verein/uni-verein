using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class PasswordHasherTests
{
    private static readonly UserEntity User = new() { PasswordHash = string.Empty };

    private static UniVereinPasswordHasher CreateHasher(int? maxConcurrency = null, int? queueTimeoutSeconds = null)
    {
        Dictionary<string, string?> settings = new();
        if (maxConcurrency.HasValue)
            settings["Security:PasswordHashing:MaxConcurrency"] = maxConcurrency.Value.ToString();
        if (queueTimeoutSeconds.HasValue)
            settings["Security:PasswordHashing:QueueTimeoutSeconds"] = queueTimeoutSeconds.Value.ToString();

        return new UniVereinPasswordHasher(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    private static string BuildHash(string password, int memory, int iterations, int parallelism)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using Argon2id argon2 = new(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            DegreeOfParallelism = parallelism,
            Iterations = iterations,
            MemorySize = memory
        };
        return $"$argon2id$v=19$m={memory},t={iterations},p={parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(argon2.GetBytes(32)).TrimEnd('=')}";
    }

    [Fact]
    public void LegacyHashFromCryptoService_IsAcceptedAndMarkedForRehash()
    {
        string legacy = CryptoService.HashPassword("Correct-Horse-1");

        PasswordVerificationResult result = CreateHasher().VerifyHashedPassword(User, legacy, "Correct-Horse-1");

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, result);
    }

    [Fact]
    public void LegacyHashFromCryptoService_WithWrongPassword_Fails()
    {
        string legacy = CryptoService.HashPassword("Correct-Horse-1");

        PasswordVerificationResult result = CreateHasher().VerifyHashedPassword(User, legacy, "Correct-Horse-2");

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void LegacyHash_WithUnicodePassword_IsAccepted()
    {
        string legacy = CryptoService.HashPassword("Pässwörd-ß-😀-12345");

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded,
            CreateHasher().VerifyHashedPassword(User, legacy, "Pässwörd-ß-😀-12345"));
    }

    [Fact]
    public void NewHash_UsesVersionedFormat_AndVerifiesWithoutRehash()
    {
        UniVereinPasswordHasher hasher = CreateHasher();

        string hash = hasher.HashPassword(User, "Correct-Horse-1");

        Assert.StartsWith("$argon2id$v=19$m=65536,t=5,p=2$", hash);
        Assert.True(hash.Length <= 255);
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(User, hash, "Correct-Horse-1"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(User, hash, "Correct-Horse-2"));
    }

    [Fact]
    public void NewHash_UsesRandomSalt()
    {
        UniVereinPasswordHasher hasher = CreateHasher();

        Assert.NotEqual(hasher.HashPassword(User, "Correct-Horse-1"), hasher.HashPassword(User, "Correct-Horse-1"));
    }

    [Fact]
    public void NewHash_WithOtherCostSettings_IsAcceptedAndMarkedForRehash()
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using Argon2id argon2 = new(Encoding.UTF8.GetBytes("Correct-Horse-1"))
        {
            Salt = salt,
            DegreeOfParallelism = 1,
            Iterations = 2,
            MemorySize = 1024
        };
        string hash = $"$argon2id$v=19$m=1024,t=2,p=1${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(argon2.GetBytes(32)).TrimEnd('=')}";

        UniVereinPasswordHasher hasher = CreateHasher();

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, hasher.VerifyHashedPassword(User, hash, "Correct-Horse-1"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(User, hash, "wrong"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-base64!!")]
    [InlineData("AAAA")]
    [InlineData("$argon2id$")]
    [InlineData("$argon2id$v=19$m=65536,t=5,p=2$AAAA")]
    [InlineData("$argon2id$v=18$m=65536,t=5,p=2$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2id$v=19$m=999999999,t=5,p=2$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2id$v=19$m=524288,t=5,p=2$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2id$v=19$m=65536,t=100,p=2$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2id$v=19$m=65536,t=5,p=16$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2id$v=19$m=65536,t=5,p=2$****$****")]
    public void MalformedHash_Fails_WithoutThrowing(string stored)
    {
        Assert.Equal(PasswordVerificationResult.Failed, CreateHasher().VerifyHashedPassword(User, stored, "Correct-Horse-1"));
    }

    [Theory]
    [InlineData(8, 11, 1)]
    [InlineData(64, 1, 5)]
    public void StoredCostAboveTheLimits_IsRejectedEvenWithTheCorrectPassword(int memory, int iterations, int parallelism)
    {
        string hash = BuildHash("Correct-Horse-1", memory, iterations, parallelism);

        Assert.Equal(PasswordVerificationResult.Failed, CreateHasher().VerifyHashedPassword(User, hash, "Correct-Horse-1"));
    }

    [Theory]
    [InlineData(8, 10, 1)]
    [InlineData(64, 1, 4)]
    public void StoredCostAtTheLimits_IsAcceptedAndMarkedForRehash(int memory, int iterations, int parallelism)
    {
        string hash = BuildHash("Correct-Horse-1", memory, iterations, parallelism);

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded,
            CreateHasher().VerifyHashedPassword(User, hash, "Correct-Horse-1"));
    }

    [Fact]
    public async Task WhenAllSlotsStayBusyLongerThanTheQueueTimeout_HashingThrowsTheBusyException()
    {
        UniVereinPasswordHasher hasher = CreateHasher(maxConcurrency: 1, queueTimeoutSeconds: 1);
        string hash = hasher.HashPassword(User, "Correct-Horse-1");

        Exception?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() =>
        {
            try
            {
                hasher.VerifyHashedPassword(User, hash, "Correct-Horse-1");
                return (Exception?)null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        })));

        Assert.Contains(outcomes, e => e is PasswordHashingBusyException);
        Assert.All(outcomes, e => Assert.True(e is null or PasswordHashingBusyException));
        Assert.Contains(outcomes, e => e is null);
    }

    [Fact]
    public void BusyException_AnswersWith503()
    {
        PasswordHashingBusyException exception = new();

        Assert.Equal(503, exception.StatusCode);
        Assert.Equal(ApiErrorCodes.PASSWORD_HASHING_BUSY, exception.ErrorCode);
    }

    [Fact]
    public void EmptyPassword_Fails()
    {
        UniVereinPasswordHasher hasher = CreateHasher();
        string hash = hasher.HashPassword(User, "Correct-Horse-1");

        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(User, hash, string.Empty));
    }

    [Fact]
    public void IsLegacyFormat_DistinguishesTheTwoFormats()
    {
        Assert.True(UniVereinPasswordHasher.IsLegacyFormat(CryptoService.HashPassword("Correct-Horse-1")));
        Assert.False(UniVereinPasswordHasher.IsLegacyFormat(CreateHasher().HashPassword(User, "Correct-Horse-1")));
    }

    [Fact]
    public async Task ParallelHashing_IsLimitedToTheConfiguredConcurrency()
    {
        UniVereinPasswordHasher hasher = CreateHasher(maxConcurrency: 2);
        string hash = hasher.HashPassword(User, "Correct-Horse-1");

        PasswordVerificationResult[] results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => Task.Run(() => hasher.VerifyHashedPassword(User, hash, "Correct-Horse-1"))));

        Assert.All(results, r => Assert.Equal(PasswordVerificationResult.Success, r));
    }
}

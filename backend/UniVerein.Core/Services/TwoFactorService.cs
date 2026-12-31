using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using OtpNet;
using UniVerein.Api.Security;
using IKeyProvider = UniVerein.Api.Security.IKeyProvider;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Identity;

namespace UniVerein.Api.Services;

public class TwoFactorService
{
    public const int RecoveryCodeCount = 10;
    public const int RecoveryCodeLength = 12;

    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int StepSeconds = 30;
    private const int Digits = 6;
    private const int SecretBytes = 20;
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    private readonly IConfiguration _config;
    private readonly IKeyProvider _keys;
    private readonly TimeProvider _timeProvider;
    private readonly TenantRepository _repo;
    private readonly UserStore _store;

    public TwoFactorService(IConfiguration config, IKeyProvider keys, TimeProvider timeProvider, TenantRepository repo, UserStore store)
    {
        _config = config;
        _keys = keys;
        _timeProvider = timeProvider;
        _repo = repo;
        _store = store;
    }

    public static string GenerateSecret()
    {
        return Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(SecretBytes));
    }

    public string BuildOtpAuthUri(string username, string secret)
    {
        string issuer = _config["TwoFactor:Issuer"] ?? "UniVerein";
        return new OtpUri(OtpType.Totp, secret, username, issuer, OtpHashMode.Sha1, Digits, StepSeconds).ToString();
    }

    public static string? NormalizeTotpCode(string? code)
    {
        string normalized = (code ?? string.Empty).Replace(" ", string.Empty);
        return normalized.Length == Digits && normalized.All(char.IsAsciiDigit) ? normalized : null;
    }

    public static bool IsTotpFormat(string? code) => NormalizeTotpCode(code) != null;

    public bool TryVerifyCode(string secret, string? code, long? lastUsedStep, out long matchedStep)
    {
        matchedStep = 0;
        string? normalized = NormalizeTotpCode(code);
        if (normalized == null)
            return false;

        Totp totp = new(Base32Encoding.ToBytes(secret), StepSeconds, OtpHashMode.Sha1, Digits);
        if (!totp.VerifyTotp(_timeProvider.GetUtcNow().UtcDateTime, normalized, out long step, new VerificationWindow(previous: 1, future: 1)))
            return false;

        if (lastUsedStep.HasValue && step <= lastUsedStep.Value)
            return false;

        matchedStep = step;
        return true;
    }

    public async Task<List<string>> ReplaceRecoveryCodesAsync(UserEntity user)
    {
        List<string> plain = new();
        for (int i = 0; i < RecoveryCodeCount; i++)
        {
            string raw = new(RandomNumberGenerator.GetItems<char>(Base32Alphabet, RecoveryCodeLength));
            plain.Add($"{raw[..4]}-{raw[4..8]}-{raw[8..]}");
        }

        await _store.ReplaceCodesAsync(user, plain, default);
        await _repo.SaveChangesAsync();

        return plain;
    }

    public string CreateChallenge(UserEntity user)
    {
        long expires = _timeProvider.GetUtcNow().Add(ChallengeLifetime).ToUnixTimeSeconds();
        string payload = $"{user.Id:N}.{StampDigest(user.SecurityStamp)}.{expires}";
        return $"{WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(payload))}.{WebEncoders.Base64UrlEncode(Sign(payload))}";
    }

    public (Guid UserId, string StampDigest)? ValidateChallenge(string? challenge)
    {
        string[] parts = (challenge ?? string.Empty).Split('.');
        if (parts.Length != 2)
            return null;

        try
        {
            string payload = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(parts[0]));
            byte[] signature = WebEncoders.Base64UrlDecode(parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(signature, Sign(payload)))
                return null;

            string[] fields = payload.Split('.');
            if (fields.Length != 3 || fields[1].Length == 0
                || !long.TryParse(fields[2], out long expires)
                || expires < _timeProvider.GetUtcNow().ToUnixTimeSeconds())
                return null;

            return Guid.TryParseExact(fields[0], "N", out Guid userId) ? (userId, fields[1]) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public Task StoreSecretAsync(UserEntity user, string secret)
    {
        return _store.SetAuthenticatorKeyAsync(user, secret, default);
    }

    public async Task<string?> ReadSecretAsync(UserEntity user)
    {
        return await _store.GetAuthenticatorKeyAsync(user, default);
    }

    public static string StampDigest(string? securityStamp)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp ?? string.Empty)), 0, 8);
    }

    private byte[] Sign(string payload)
    {
        using HMACSHA256 hmac = new(_keys.GetJwtSigningKey(_repo.CurrentTenantId));
        return hmac.ComputeHash(Encoding.UTF8.GetBytes($"2fa-challenge:{payload}"));
    }

}

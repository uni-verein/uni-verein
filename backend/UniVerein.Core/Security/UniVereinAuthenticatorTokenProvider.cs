using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Identity;

namespace UniVerein.Api.Security;

public class UniVereinAuthenticatorTokenProvider : IUserTwoFactorTokenProvider<UserEntity>
{
    private readonly UserStore _store;
    private readonly TwoFactorService _twoFactor;

    public UniVereinAuthenticatorTokenProvider(UserStore store, TwoFactorService twoFactor)
    {
        _store = store;
        _twoFactor = twoFactor;
    }

    public Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<UserEntity> manager, UserEntity user)
    {
        return Task.FromResult(false);
    }

    public Task<string> GenerateAsync(string purpose, UserManager<UserEntity> manager, UserEntity user)
    {
        return Task.FromResult(string.Empty);
    }

    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<UserEntity> manager, UserEntity user)
    {
        string? key = await manager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
            return false;

        if (!_twoFactor.TryVerifyCode(key, token, user.TotpLastUsedStep, out long step))
            return false;

        return await _store.TryAdvanceTotpStepAsync(user, step, default);
    }
}

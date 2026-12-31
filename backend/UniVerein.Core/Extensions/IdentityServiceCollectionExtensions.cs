using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UniVerein.Api.Security;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Identity;

namespace UniVerein.Api.Extensions;

public static class IdentityServiceCollectionExtensions
{
    public const string AuthenticatorProvider = "Authenticator";

    public static IServiceCollection AddUniVereinIdentity(this IServiceCollection services)
    {
        services.TryAddScoped<IUserDataProtector, CryptoUserDataProtector>();
        services.AddUniVereinDataProtection();
        services.TryAddSingleton(sp => AccountTokenOptions.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
        services.TryAddScoped<TenantBoundDataProtectionProvider>();
        services.TryAddSingleton<UniVereinPasswordHasher>();
        services.TryAddSingleton<IPasswordHasher<UserEntity>>(sp => sp.GetRequiredService<UniVereinPasswordHasher>());
        services.TryAddScoped<ILookupNormalizer, UniVereinLookupNormalizer>();
        services.TryAddScoped<IUserValidator<UserEntity>, UniVereinUserValidator>();
        services.TryAddScoped<IPasswordValidator<UserEntity>, UniVereinPasswordValidator>();
        services.TryAddScoped<IUserClaimsPrincipalFactory<UserEntity>, UniVereinClaimsPrincipalFactory>();
        services.TryAddScoped<IUserStore<UserEntity>>(sp => sp.GetRequiredService<UserStore>());
        services.TryAddScoped<IUserConfirmation<UserEntity>, DefaultUserConfirmation<UserEntity>>();

        services.AddIdentityCore<UserEntity>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.User.AllowedUserNameCharacters = string.Empty;
                options.Lockout.AllowedForNewUsers = false;
                options.SignIn.RequireConfirmedEmail = false;
                options.SignIn.RequireConfirmedAccount = false;
                options.Tokens.AuthenticatorTokenProvider = AuthenticatorProvider;
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
                options.ClaimsIdentity.UserNameClaimType = ClaimTypes.Name;
                options.ClaimsIdentity.UserIdClaimType = ClaimTypes.NameIdentifier;
                options.ClaimsIdentity.RoleClaimType = ClaimTypes.Role;
                options.ClaimsIdentity.SecurityStampClaimType = AppClaimTypes.SecurityStamp;
            })
            .AddSignInManager()
            .AddTokenProvider<UniVereinAuthenticatorTokenProvider>(AuthenticatorProvider)
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName)
            .AddTokenProvider<UserInvitationTokenProvider>(UserInvitationTokenProvider.ProviderName);

        return services;
    }
}

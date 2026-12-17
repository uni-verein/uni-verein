using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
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
        services.AddScoped<IUserDataProtector, CryptoUserDataProtector>();
        services.AddSingleton<UniVereinPasswordHasher>();
        services.AddSingleton<IPasswordHasher<UserEntity>>(sp => sp.GetRequiredService<UniVereinPasswordHasher>());
        services.AddScoped<ILookupNormalizer, UniVereinLookupNormalizer>();
        services.AddScoped<IUserValidator<UserEntity>, UniVereinUserValidator>();
        services.AddScoped<IPasswordValidator<UserEntity>, UniVereinPasswordValidator>();
        services.AddScoped<IUserClaimsPrincipalFactory<UserEntity>, UniVereinClaimsPrincipalFactory>();
        services.AddScoped<IUserStore<UserEntity>>(sp => sp.GetRequiredService<UserStore>());
        services.TryAddScoped<IUserConfirmation<UserEntity>, DefaultUserConfirmation<UserEntity>>();

        services.AddIdentityCore<UserEntity>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.User.AllowedUserNameCharacters = string.Empty;
                options.Lockout.AllowedForNewUsers = false;
                options.SignIn.RequireConfirmedEmail = false;
                options.SignIn.RequireConfirmedAccount = false;
                options.Tokens.AuthenticatorTokenProvider = AuthenticatorProvider;
                options.ClaimsIdentity.UserNameClaimType = ClaimTypes.Name;
                options.ClaimsIdentity.UserIdClaimType = ClaimTypes.NameIdentifier;
                options.ClaimsIdentity.RoleClaimType = ClaimTypes.Role;
                options.ClaimsIdentity.SecurityStampClaimType = AppClaimTypes.SecurityStamp;
            })
            .AddSignInManager()
            .AddTokenProvider<UniVereinAuthenticatorTokenProvider>(AuthenticatorProvider);

        return services;
    }
}

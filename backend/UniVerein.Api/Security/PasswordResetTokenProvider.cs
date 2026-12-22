using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class PasswordResetTokenProvider : DataProtectorTokenProvider<UserEntity>
{
    public const string ProviderName = "PasswordReset";

    public PasswordResetTokenProvider(TenantBoundDataProtectionProvider dataProtection, AccountTokenOptions options,
        ILogger<DataProtectorTokenProvider<UserEntity>> logger)
        : base(dataProtection,
            Microsoft.Extensions.Options.Options.Create(new DataProtectionTokenProviderOptions
            {
                Name = ProviderName,
                TokenLifespan = options.PasswordResetLifetime
            }), logger)
    {
    }
}

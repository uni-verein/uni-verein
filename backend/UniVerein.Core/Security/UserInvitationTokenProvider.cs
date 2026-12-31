using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class UserInvitationTokenProvider : DataProtectorTokenProvider<UserEntity>
{
    public const string ProviderName = "UserInvitation";
    public const string Purpose = "UserInvitation";

    public UserInvitationTokenProvider(TenantBoundDataProtectionProvider dataProtection, AccountTokenOptions options,
        ILogger<DataProtectorTokenProvider<UserEntity>> logger)
        : base(dataProtection,
            Microsoft.Extensions.Options.Options.Create(new DataProtectionTokenProviderOptions
            {
                Name = ProviderName,
                TokenLifespan = options.InvitationLifetime
            }), logger)
    {
    }
}

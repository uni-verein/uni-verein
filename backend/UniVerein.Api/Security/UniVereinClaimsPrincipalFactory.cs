using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class UniVereinClaimsPrincipalFactory : IUserClaimsPrincipalFactory<UserEntity>
{
    public const string AuthenticationType = "UniVerein";

    private readonly UserManager<UserEntity> _users;

    public UniVereinClaimsPrincipalFactory(UserManager<UserEntity> users)
    {
        _users = users;
    }

    public async Task<ClaimsPrincipal> CreateAsync(UserEntity user)
    {
        List<Claim> claims = new()
        {
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(AppClaimTypes.Tenant, user.TenantId.ToString()),
            new Claim(AppClaimTypes.SecurityStamp, user.SecurityStamp ?? throw new InvalidOperationException("The user has no security stamp."))
        };

        claims.AddRange(await _users.GetClaimsAsync(user));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationType, ClaimTypes.Name, ClaimTypes.Role));
    }
}

using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using UniVerein.Api.Security;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services;

public class JwtService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    private readonly IConfiguration _config;
    private readonly IKeyProvider _keys;
    private readonly IUserClaimsPrincipalFactory<UserEntity> _claimsFactory;

    public JwtService(IConfiguration config, IKeyProvider keys, IUserClaimsPrincipalFactory<UserEntity> claimsFactory)
    {
        _config = config;
        _keys = keys;
        _claimsFactory = claimsFactory;
    }

    public async Task<string> CreateTokenAsync(UserEntity userEntity)
    {
        SymmetricSecurityKey key = new(_keys.GetJwtSigningKey(userEntity.TenantId));
        SigningCredentials creds = new(key, SecurityAlgorithms.HmacSha256);
        ClaimsPrincipal principal = await _claimsFactory.CreateAsync(userEntity);

        JwtSecurityToken token = new(
            issuer: _config["Jwt:Issuer"],
            audience: TokenAudience.For(userEntity.TenantId),
            claims: principal.Claims,
            expires: DateTime.UtcNow.Add(Lifetime),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<string> IssueSessionAsync(HttpContext context, UserEntity userEntity)
    {
        string token = await CreateTokenAsync(userEntity);
        AuthCookie.Append(context, token, DateTimeOffset.UtcNow.Add(Lifetime));
        return token;
    }
}

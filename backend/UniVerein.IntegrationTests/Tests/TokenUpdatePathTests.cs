using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TokenUpdatePathTests : IntegrationTestBase
{
    private const string Password = "Update-Path-1234";

    public TokenUpdatePathTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task ATokenOfTheVersionBeforeTheUpdate_IsRejectedAndTheLoginIssuesAWorkingOne()
    {
        // Arrange
        Guid userId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Users.Add(new UserEntity
            {
                Id = userId,
                Username = "update-path-admin",
                PasswordHash = CryptoService.HashPassword(Password),
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = UserRole.ADMIN
            });
            await db.SaveChangesAsync();
        });
        string previousToken = CreateTokenOfThePreviousVersion(userId);

        // Act
        HttpResponseMessage withPreviousToken = await CreateClient().WithBearerToken(previousToken).GetAsync("/auth/me");
        HttpResponseMessage login = await CreateClient().PostAsJsonAsync("/auth/login",
            new LoginRequest { Username = "update-path-admin", Password = Password });
        string newToken = (await login.Content.ReadFromJsonAsync<LoginApiResult>())!.Token;
        HttpResponseMessage withNewToken = await CreateClient().WithBearerToken(newToken).GetAsync("/auth/me");

        // Assert
        withPreviousToken.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        withNewToken.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TheStandaloneKeyOfTheDefaultTenantIsStillTheConfiguredJwtKey()
    {
        // Arrange
        IConfiguration configuration = GetService<IConfiguration>();
        Guid userId = EnsureActorUser(UserRole.ADMIN);
        string token = JwtTestHelper.CreateToken(configuration, userId, "admin", UserRole.ADMIN);

        // Act
        JwtSecurityToken parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);
        HttpResponseMessage response = await CreateClient().WithBearerToken(token).GetAsync("/auth/me");

        // Assert
        parsed.Audiences.ShouldBe([TenantEntity.DefaultId.ToString("D")]);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private string CreateTokenOfThePreviousVersion(Guid userId)
    {
        IConfiguration configuration = GetService<IConfiguration>();
        SigningCredentials credentials = new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!)),
            SecurityAlgorithms.HmacSha256);
        JwtSecurityToken token = new(
            issuer: configuration["Jwt:Issuer"],
            audience: configuration["Jwt:Issuer"],
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, "update-path-admin"),
                new Claim(ClaimTypes.Role, UserRole.ADMIN.ToString()),
                new Claim("security_stamp", JwtTestHelper.TestSecurityStamp),
                new Claim("tenant_id", TenantEntity.DefaultId.ToString())
            ],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

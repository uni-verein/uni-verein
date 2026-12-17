using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class UserLookupAcrossTenantsTests : IntegrationTestBase
{
    private const string Password = "Test1234!Ok-Pw";
    private const string Rfc6238Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
    private const string Rfc6238CodeAt59Seconds = "287082";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public UserLookupAcrossTenantsTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }

    private async Task<Guid> AddUserAsync(Guid tenantId, string username, string password = Password,
        UserRole role = UserRole.USER, Action<UserEntity>? configure = null)
    {
        Guid userId = Guid.NewGuid();
        await WithTenantContext(tenantId, async db =>
        {
            UserEntity user = new()
            {
                Id = userId,
                Username = username,
                PasswordHash = CryptoService.HashPassword(password),
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = role
            };
            configure?.Invoke(user);
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return userId;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string username, string password)
    {
        return client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = username, Password = password });
    }

    private async Task<UserEntity> ReadUserAsync(Guid tenantId, Guid userId)
    {
        UserEntity user = null!;
        await WithTenantContext(tenantId, async db =>
            user = await db.Users.IgnoreQueryFilters(QueryFilter.SOFT_DELETE).AsNoTracking().SingleAsync(u => u.Id == userId));
        return user;
    }

    private static HttpRequestMessage Patch(string url, object body)
    {
        return new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body) };
    }

    private static async Task<string> BodyWithoutTraceIdAsync(HttpResponseMessage response)
    {
        return Regex.Replace(await response.Content.ReadAsStringAsync(), "\"traceId\":\"[^\"]*\"", "\"traceId\":\"\"");
    }

    private static List<string> HeaderNames(HttpResponseMessage response)
    {
        return response.Headers.Concat(response.Content.Headers)
            .Select(h => h.Key)
            .Where(name => !name.Equals("Date", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    [Fact]
    public async Task Login_WithUserNameAndPasswordOfAnotherTenant_IsRejected()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await AddUserAsync(otherTenant, "only-in-tenant-b");
        await AddUserAsync(TenantEntity.DefaultId, "only-in-tenant-a");
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage own = await LoginAsync(client, "only-in-tenant-a", Password);
        HttpResponseMessage foreign = await LoginAsync(client, "only-in-tenant-b", Password);

        // Assert
        own.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreign.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithTheSameUserNameInBothTenants_OnlyAcceptsThePasswordOfTheCurrentTenant()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await AddUserAsync(otherTenant, "shared-name", "Password-of-tenant-B1");
        await AddUserAsync(TenantEntity.DefaultId, "shared-name", "Password-of-tenant-A1");
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage withPasswordOfA = await LoginAsync(client, "shared-name", "Password-of-tenant-A1");
        HttpResponseMessage withPasswordOfB = await LoginAsync(client, "shared-name", "Password-of-tenant-B1");

        // Assert
        withPasswordOfA.StatusCode.ShouldBe(HttpStatusCode.OK);
        withPasswordOfB.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithAUserOfAnotherTenant_IsIndistinguishableFromAnUnknownUserAndTouchesNothing()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        Guid foreignUserId = await AddUserAsync(otherTenant, "only-in-tenant-b");
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage foreign = await LoginAsync(client, "only-in-tenant-b", Password);
        HttpResponseMessage unknown = await LoginAsync(client, "exists-in-no-tenant", Password);
        UserEntity foreignUser = await ReadUserAsync(otherTenant, foreignUserId);

        // Assert
        foreign.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknown.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await BodyWithoutTraceIdAsync(foreign)).ShouldBe(await BodyWithoutTraceIdAsync(unknown));
        HeaderNames(foreign).ShouldBe(HeaderNames(unknown));
        foreignUser.FailedAttempts.ShouldBe(0);
        foreignUser.LastFailedLoginAttempt.ShouldBeNull();
        foreignUser.BlockingLoginTimeout.ShouldBeNull();
    }

    [Fact]
    public async Task UserEndpoints_DoNotListChangeOrDeleteUsersOfAnotherTenant()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        Guid foreignUserId = await AddUserAsync(otherTenant, "only-in-tenant-b");
        HttpClient admin = CreateAdminClient();

        // Act
        HttpResponseMessage list = await admin.GetAsync("/users");
        List<UserResult> users = (await list.Content.ReadFromJsonAsync<UserResults>(JsonOptions))!.Items;
        HttpResponseMessage update = await admin.SendAsync(Patch($"/users/{foreignUserId}", new { username = "hijacked" }));
        HttpResponseMessage delete = await admin.DeleteAsync($"/users/{foreignUserId}");
        UserEntity foreignUser = await ReadUserAsync(otherTenant, foreignUserId);

        // Assert
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        users.ShouldNotBeEmpty();
        users.ShouldNotContain(u => u.Id == foreignUserId);
        users.ShouldNotContain(u => u.Username == "only-in-tenant-b");
        update.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        delete.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreignUser.Username.ShouldBe("only-in-tenant-b");
        foreignUser.DeletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task OwnUsers_AreStillFoundOnTheSameEndpoints()
    {
        // Arrange
        Guid ownUserId = await AddUserAsync(TenantEntity.DefaultId, "only-in-tenant-a");
        HttpClient admin = CreateAdminClient();

        // Act
        HttpResponseMessage list = await admin.GetAsync("/users");
        List<UserResult> users = (await list.Content.ReadFromJsonAsync<UserResults>(JsonOptions))!.Items;
        HttpResponseMessage update = await admin.SendAsync(Patch($"/users/{ownUserId}", new { username = "renamed-in-tenant-a" }));
        HttpResponseMessage delete = await admin.DeleteAsync($"/users/{ownUserId}");

        // Assert
        users.ShouldContain(u => u.Id == ownUserId);
        update.StatusCode.ShouldBe(HttpStatusCode.OK);
        delete.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task CreatingAUser_WithTheNameOfAUserOfAnotherTenant_IsAllowedOnlyOncePerTenant()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        Guid foreignUserId = await AddUserAsync(otherTenant, "taken-in-tenant-b");
        HttpClient admin = CreateAdminClient();
        UserRequest request = new() { Username = "taken-in-tenant-b", Password = "Password-12345", Role = UserRole.USER };

        // Act
        HttpResponseMessage first = await admin.PostAsJsonAsync("/users", request);
        HttpResponseMessage second = await admin.PostAsJsonAsync("/users", request);
        UserEntity foreignUser = await ReadUserAsync(otherTenant, foreignUserId);

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        foreignUser.Username.ShouldBe("taken-in-tenant-b");
    }

    [Theory]
    [InlineData("/auth/me")]
    [InlineData("/users")]
    public async Task Token_OfAUserOfAnotherTenant_IsRejectedWhateverTheTenantClaim(string path)
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        Guid foreignUserId = await AddUserAsync(otherTenant, "foreign-admin", role: UserRole.ADMIN);
        Guid ownUserId = EnsureActorUser(UserRole.ADMIN);
        IConfiguration configuration = GetService<IConfiguration>();

        HttpClient own = CreateClient().WithBearerToken(JwtTestHelper.CreateToken(
            configuration, ownUserId, "own-admin", UserRole.ADMIN, tenantId: TenantEntity.DefaultId));
        HttpClient foreignWithClaimOfItsTenant = CreateClient().WithBearerToken(JwtTestHelper.CreateToken(
            configuration, foreignUserId, "foreign-admin", UserRole.ADMIN, tenantId: otherTenant));
        HttpClient foreignWithClaimOfTheCurrentTenant = CreateClient().WithBearerToken(JwtTestHelper.CreateToken(
            configuration, foreignUserId, "foreign-admin", UserRole.ADMIN, tenantId: TenantEntity.DefaultId));
        HttpClient foreignWithoutClaim = CreateClient().WithBearerToken(JwtTestHelper.CreateToken(
            configuration, foreignUserId, "foreign-admin", UserRole.ADMIN, includeTenant: false));

        // Act
        HttpResponseMessage ownResponse = await own.GetAsync(path);
        HttpResponseMessage claimOfItsTenant = await foreignWithClaimOfItsTenant.GetAsync(path);
        HttpResponseMessage claimOfTheCurrentTenant = await foreignWithClaimOfTheCurrentTenant.GetAsync(path);
        HttpResponseMessage withoutClaim = await foreignWithoutClaim.GetAsync(path);

        // Assert
        ownResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        claimOfItsTenant.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        claimOfTheCurrentTenant.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        withoutClaim.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TwoFactorLogin_WithAChallengeOfAUserOfAnotherTenant_IsRejected()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        TwoFactorService twoFactor = GetService<TwoFactorService>();
        void EnableTwoFactor(UserEntity user)
        {
            user.TotpEnabled = true;
            user.TotpSecret = GetService<CryptoService>().Encrypt(Rfc6238Secret);
        }

        Guid ownUserId = await AddUserAsync(TenantEntity.DefaultId, "own-two-factor-user", configure: EnableTwoFactor);
        Guid foreignUserId = await AddUserAsync(otherTenant, "foreign-two-factor-user", configure: EnableTwoFactor);
        DateTimeOffset originalTime = Factory.FakeTime.GetUtcNow();

        try
        {
            Factory.FakeTime.SetUtcNow(DateTimeOffset.FromUnixTimeSeconds(59));
            string ownChallenge = twoFactor.CreateChallenge(new UserEntity { Id = ownUserId, PasswordHash = string.Empty, SecurityStamp = JwtTestHelper.TestSecurityStamp });
            string foreignChallenge = twoFactor.CreateChallenge(new UserEntity { Id = foreignUserId, PasswordHash = string.Empty, SecurityStamp = JwtTestHelper.TestSecurityStamp });
            HttpClient client = CreateClient();

            // Act
            HttpResponseMessage own = await client.PostAsJsonAsync("/auth/login/2fa",
                new TwoFactorLoginRequest { Challenge = ownChallenge, Code = Rfc6238CodeAt59Seconds });
            HttpResponseMessage foreign = await client.PostAsJsonAsync("/auth/login/2fa",
                new TwoFactorLoginRequest { Challenge = foreignChallenge, Code = Rfc6238CodeAt59Seconds });

            // Assert
            own.StatusCode.ShouldBe(HttpStatusCode.OK);
            foreign.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        finally
        {
            Factory.FakeTime.SetUtcNow(originalTime);
        }
    }

    [Fact]
    public async Task Token_WithoutTheTenantClaim_IsRejected()
    {
        // Arrange
        Guid userId = EnsureActorUser(UserRole.USER);
        HttpClient client = CreateClient().WithBearerToken(
            JwtTestHelper.CreateToken(GetService<IConfiguration>(), userId, "user", UserRole.USER, includeTenant: false));

        // Act
        HttpResponseMessage response = await client.GetAsync("/auth/me");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UserByEmail_OfAnotherTenant_IsNotFound()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await CreateUserInTenantAsync(otherTenant, "email-user-b", "only-in-b@example.org");
        await CreateUserInTenantAsync(TenantEntity.DefaultId, "email-user-a", "only-in-a@example.org");
        await CreateUserInTenantAsync(otherTenant, "same-mail-b", "shared@example.org");
        await CreateUserInTenantAsync(TenantEntity.DefaultId, "same-mail-a", "shared@example.org");

        // Act
        UserEntity? ownByEmail = await FindByEmailAsync(TenantEntity.DefaultId, "only-in-a@example.org");
        UserEntity? foreignByEmail = await FindByEmailAsync(TenantEntity.DefaultId, "only-in-b@example.org");
        UserEntity? sharedInOwn = await FindByEmailAsync(TenantEntity.DefaultId, "SHARED@example.org");
        UserEntity? sharedInOther = await FindByEmailAsync(otherTenant, "shared@example.org");

        // Assert
        ownByEmail.ShouldNotBeNull();
        foreignByEmail.ShouldBeNull();
        sharedInOwn.ShouldNotBeNull();
        sharedInOwn.Username.ShouldBe("same-mail-a");
        sharedInOther.ShouldNotBeNull();
        sharedInOther.Username.ShouldBe("same-mail-b");
    }

    private async Task CreateUserInTenantAsync(Guid tenantId, string username, string email)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        (UserOperationResult result, _) = await scope.ServiceProvider.GetRequiredService<UserAccountService>()
            .CreateAsync(username, email, Password, UserRole.USER);
        result.Succeeded.ShouldBeTrue(result.Error + " " + result.Message);
    }

    private async Task<UserEntity?> FindByEmailAsync(Guid tenantId, string email)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        return await scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>().FindByEmailAsync(email);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Shouldly;
using Xunit;
using UniVerein.Api.Models.Enums;

namespace UniVerein.IntegrationTests.Tests;

public class UserIdentityTests : IntegrationTestBase
{
    private const string Password = "Test1234!Ok-Pw";

    public UserIdentityTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task LoginWithALegacyHash_RewritesTheHashAndKeepsWorking()
    {
        // Arrange
        string legacyHash = CryptoService.HashPassword(Password);
        Guid userId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Users.Add(new UserEntity
            {
                Id = userId,
                Username = "legacy-user",
                PasswordHash = legacyHash,
                Role = UserRole.USER,
                SecurityStamp = Guid.NewGuid().ToString("N")
            });
            await db.SaveChangesAsync();
        });
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage first = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = "legacy-user", Password = Password });
        string rewritten = await StoredHashAsync(userId);
        HttpResponseMessage second = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = "LEGACY-USER", Password = Password });
        string afterSecond = await StoredHashAsync(userId);
        HttpResponseMessage wrong = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = "legacy-user", Password = "Wrong1234!" });

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        rewritten.ShouldStartWith("$argon2id$");
        rewritten.ShouldNotBe(legacyHash);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        afterSecond.ShouldBe(rewritten);
        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task LoginWithALegacyHash_ReturnsATokenThatIsAcceptedRightAway()
    {
        // Arrange
        Guid userId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Users.Add(new UserEntity
            {
                Id = userId,
                Username = "legacy-session",
                PasswordHash = CryptoService.HashPassword(Password),
                Role = UserRole.USER,
                SecurityStamp = Guid.NewGuid().ToString("N")
            });
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage login = await CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest { Username = "legacy-session", Password = Password });
        string token = SessionToken(login);
        HttpResponseMessage me = await CreateClient().WithBearerToken(token).GetAsync("/auth/me");

        // Assert
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task StoredClaim_AppearsInThePrincipalAfterTheRoleClaim()
    {
        // Arrange
        UserEntity user = await CreateUserAsync(TenantEntity.DefaultId, "claim-user", UserRole.FINANCIAL_MANAGER);
        Claim permission = new(AppClaimTypes.Permission, "invoices.read");

        // Act
        UserOperationResult added = await WithUserAsync(TenantEntity.DefaultId, user.Id, (accounts, loaded) => accounts.AddClaimAsync(loaded, permission));
        ClaimsPrincipal principal = await PrincipalAsync(TenantEntity.DefaultId, user.Id);

        // Assert
        added.Succeeded.ShouldBeTrue();
        ClaimsIdentity identity = principal.Identities.Single();
        identity.Claims.First().Type.ShouldBe(ClaimTypes.Role);
        identity.Claims.First().Value.ShouldBe(nameof(UserRole.FINANCIAL_MANAGER));
        identity.Claims.ShouldContain(x => x.Type == AppClaimTypes.Permission && x.Value == "invoices.read");
        identity.FindFirst(AppClaimTypes.Tenant)!.Value.ShouldBe(TenantEntity.DefaultId.ToString());
        identity.FindFirst(AppClaimTypes.SecurityStamp).ShouldNotBeNull();
    }

    [Fact]
    public async Task AddingAndRemovingAClaim_EndsTheSessionsOfThatUser()
    {
        // Arrange
        (HttpClient client, Guid userId) = await CreateUserAndClientAsync(UserRole.USER, "claim-session");
        (await client.GetAsync("/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        Claim permission = new(AppClaimTypes.Permission, "members.export");

        // Act
        UserOperationResult added = await WithUserAsync(TenantEntity.DefaultId, userId, (accounts, loaded) => accounts.AddClaimAsync(loaded, permission));
        string afterAdd = (await client.GetAsync("/auth/me")).StatusCode.ToString();
        string freshStamp = await StampAsync(userId);
        UserOperationResult removed = await WithUserAsync(TenantEntity.DefaultId, userId, (accounts, loaded) => accounts.RemoveClaimAsync(loaded, permission));
        string afterRemove = await StampAsync(userId);

        // Assert
        added.Succeeded.ShouldBeTrue();
        removed.Succeeded.ShouldBeTrue();
        afterAdd.ShouldBe(HttpStatusCode.Unauthorized.ToString());
        freshStamp.ShouldNotBe(JwtTestHelper.TestSecurityStamp);
        afterRemove.ShouldNotBe(freshStamp);
    }

    [Fact]
    public async Task ReplacingAClaim_ChangesTheSecurityStamp()
    {
        // Arrange
        UserEntity user = await CreateUserAsync(TenantEntity.DefaultId, "claim-replace", UserRole.USER);
        Claim old = new(AppClaimTypes.Permission, "a");
        await WithUserAsync(TenantEntity.DefaultId, user.Id, (accounts, loaded) => accounts.AddClaimAsync(loaded, old));
        string stampBefore = await StampAsync(user.Id);

        // Act
        UserOperationResult replaced = await WithUserAsync(TenantEntity.DefaultId, user.Id,
            (accounts, loaded) => accounts.ReplaceClaimAsync(loaded, old, new Claim(AppClaimTypes.Permission, "b")));
        IList<Claim> claims = await WithUserAsync(TenantEntity.DefaultId, user.Id, (accounts, loaded) => accounts.GetClaimsAsync(loaded));

        // Assert
        replaced.Succeeded.ShouldBeTrue();
        claims.Select(x => x.Value).ShouldBe(["b"]);
        (await StampAsync(user.Id)).ShouldNotBe(stampBefore);
    }

    [Fact]
    public async Task Claims_AreIsolatedBetweenTenants()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        UserEntity own = await CreateUserAsync(TenantEntity.DefaultId, "claims-own", UserRole.USER);
        UserEntity foreign = await CreateUserAsync(otherTenant, "claims-foreign", UserRole.USER);
        Claim permission = new(AppClaimTypes.Permission, "shared.permission");
        await WithUserAsync(TenantEntity.DefaultId, own.Id, (accounts, loaded) => accounts.AddClaimAsync(loaded, permission));
        await WithUserAsync(otherTenant, foreign.Id, (accounts, loaded) => accounts.AddClaimAsync(loaded, permission));

        // Act
        IList<Claim> ownClaimsSeenFromOther = await InTenantAsync(otherTenant, (accounts, _) => accounts.GetClaimsAsync(own));
        IList<UserEntity> holdersInDefault = await InTenantAsync(TenantEntity.DefaultId,
            async (_, users) => await users.GetUsersForClaimAsync(permission));
        IList<UserEntity> holdersInOther = await InTenantAsync(otherTenant,
            async (_, users) => await users.GetUsersForClaimAsync(permission));

        // Assert
        ownClaimsSeenFromOther.ShouldBeEmpty();
        holdersInDefault.Select(x => x.Id).ShouldBe([own.Id]);
        holdersInOther.Select(x => x.Id).ShouldBe([foreign.Id]);
    }

    [Fact]
    public async Task AddingAClaimToAUserOfAnotherTenant_IsRejected()
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        UserEntity foreign = await CreateUserAsync(otherTenant, "claims-victim", UserRole.USER);

        // Act
        Func<Task> act = () => InTenantAsync(TenantEntity.DefaultId,
            (accounts, _) => accounts.AddClaimAsync(foreign, new Claim(AppClaimTypes.Permission, "stolen")));

        // Assert
        await act.ShouldThrowAsync<Exception>();
        (await WithUserAsync(otherTenant, foreign.Id, (accounts, loaded) => accounts.GetClaimsAsync(loaded))).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeletingOrDemotingTheLastAdmin_IsRefusedByTheService()
    {
        // Arrange
        UserEntity admin = await CreateUserAsync(TenantEntity.DefaultId, "only-admin", UserRole.ADMIN);
        await WithDbContext(async db =>
        {
            await db.Users.IgnoreQueryFilters().Where(x => x.Role == UserRole.ADMIN && x.Id != admin.Id).ExecuteDeleteAsync();
        });
        Guid someoneElse = Guid.NewGuid();

        // Act
        UserOperationResult deleted = await WithUserAsync(TenantEntity.DefaultId, admin.Id, (accounts, loaded) => accounts.DeleteAsync(loaded, someoneElse));
        UserOperationResult demoted = await WithUserAsync(TenantEntity.DefaultId, admin.Id,
            (accounts, loaded) => accounts.UpdateAsync(loaded, new UserChange(null, null, null, UserRole.USER), someoneElse));

        // Assert
        deleted.Error.ShouldBe(UserOperationError.LAST_ADMIN);
        demoted.Error.ShouldBe(UserOperationError.LAST_ADMIN);
        (await WithUserAsync(TenantEntity.DefaultId, admin.Id, (_, loaded) => Task.FromResult(loaded.Role))).ShouldBe(UserRole.ADMIN);
    }

    [Fact]
    public async Task AdminCannotChangeOrDeleteTheOwnAccount()
    {
        // Arrange
        UserEntity admin = await CreateUserAsync(TenantEntity.DefaultId, "self-admin", UserRole.ADMIN);
        await CreateUserAsync(TenantEntity.DefaultId, "second-admin", UserRole.ADMIN);

        // Act
        UserOperationResult deleted = await WithUserAsync(TenantEntity.DefaultId, admin.Id, (accounts, loaded) => accounts.DeleteAsync(loaded, admin.Id));
        UserOperationResult demoted = await WithUserAsync(TenantEntity.DefaultId, admin.Id,
            (accounts, loaded) => accounts.UpdateAsync(loaded, new UserChange(null, null, null, UserRole.USER), admin.Id));

        // Assert
        deleted.Error.ShouldBe(UserOperationError.OWN_ACCOUNT_DELETION);
        demoted.Succeeded.ShouldBeFalse();
    }

    private async Task<UserEntity> CreateUserAsync(Guid tenantId, string username, UserRole role)
    {
        return await InTenantAsync(tenantId, async (accounts, _) =>
        {
            (UserOperationResult result, UserEntity? user) = await accounts.CreateAsync(username, null, Password, role);
            result.Succeeded.ShouldBeTrue(result.Error + " " + result.Message);
            return user!;
        });
    }

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<UserAccountService, UserManager<UserEntity>, Task<T>> action)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        return await action(scope.ServiceProvider.GetRequiredService<UserAccountService>(),
            scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>());
    }

    private async Task<T> WithUserAsync<T>(Guid tenantId, Guid userId, Func<UserAccountService, UserEntity, Task<T>> action)
    {
        return await InTenantAsync(tenantId, async (accounts, users) =>
            await action(accounts, (await users.FindByIdAsync(userId.ToString()))!));
    }

    private async Task<ClaimsPrincipal> PrincipalAsync(Guid tenantId, Guid userId)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        UserEntity user = (await scope.ServiceProvider.GetRequiredService<UserManager<UserEntity>>().FindByIdAsync(userId.ToString()))!;
        return await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<UserEntity>>().CreateAsync(user);
    }

    private async Task<string> StoredHashAsync(Guid userId)
    {
        string hash = string.Empty;
        await WithDbContext(async db => hash = await db.Users.IgnoreQueryFilters().Where(x => x.Id == userId).Select(x => x.PasswordHash!).SingleAsync());
        return hash;
    }

    private async Task<string> StampAsync(Guid userId)
    {
        string stamp = string.Empty;
        await WithDbContext(async db => stamp = await db.Users.IgnoreQueryFilters().Where(x => x.Id == userId).Select(x => x.SecurityStamp!).SingleAsync());
        return stamp;
    }

    private static string SessionToken(HttpResponseMessage response)
    {
        string cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("uv_auth=", StringComparison.Ordinal));
        return cookie.Split(';')[0]["uv_auth=".Length..];
    }
}

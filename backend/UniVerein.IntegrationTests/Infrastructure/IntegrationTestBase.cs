using System.Net;
using System.Net.Http.Json;
using System.Text;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Entities;
using Xunit;

namespace UniVerein.IntegrationTests.Infrastructure;

public abstract class IntegrationTestBase : IClassFixture<UniVereinWebApplicationFactory>, IAsyncLifetime
{
    protected readonly UniVereinWebApplicationFactory Factory;
    protected readonly Guid UserId = Guid.NewGuid();
    private IServiceScope _scope = null!;
    private UserRole? _actorRole;
    private readonly Dictionary<UserRole, Guid> _otherActorIds = new();
    protected IServiceProvider ScopedServices => _scope.ServiceProvider;

    protected IntegrationTestBase(UniVereinWebApplicationFactory factory)
    {
        Factory = factory;
        _scope = Factory.Services.CreateScope();
    }

    public virtual async Task InitializeAsync()
    {
        await Factory.InitializeAsync();
        await Factory.ResetDatabaseAsync();
    }

    public virtual Task DisposeAsync()
    {
        _scope.Dispose();
        return Task.CompletedTask;
    }

    protected HttpClient CreateClient()
    {
        return Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });
    }

    protected async Task<(HttpClient Client, Guid UserId)> CreateUserAndClientAsync(UserRole role, string username)
    {
        Guid userId = Guid.NewGuid();
        AppDbContext db = GetService<AppDbContext>();
        db.Users.Add(new UserEntity
        {
            Id = userId,
            Username = username,
            PasswordHash = CryptoService.HashPassword("Test1234!"),
            SecurityStamp = JwtTestHelper.TestSecurityStamp,
            Role = role
        });
        await db.SaveChangesAsync();

        IConfiguration configuration = GetService<IConfiguration>();
        HttpClient client = role switch
        {
            UserRole.ADMIN => CreateClient().AsAdmin(configuration, userId),
            UserRole.FINANCIAL_MANAGER => CreateClient().AsFinancialUser(configuration, userId),
            _ => CreateClient().AsUser(configuration, userId)
        };

        return (client, userId);
    }

    protected HttpClient CreateAdminClient()
    {
        IConfiguration configuration = Factory.Services.GetRequiredService<IConfiguration>();
        return CreateClient().AsAdmin(configuration, EnsureActorUser(UserRole.ADMIN));
    }

    private HttpClient CreateUserClient()
    {
        IConfiguration configuration = Factory.Services.GetRequiredService<IConfiguration>();
        return CreateClient().AsUser(configuration, EnsureActorUser(UserRole.USER));
    }

    protected HttpClient CreateFinancialUserClient()
    {
        IConfiguration configuration = Factory.Services.GetRequiredService<IConfiguration>();
        return CreateClient().AsFinancialUser(configuration, EnsureActorUser(UserRole.FINANCIAL_MANAGER));
    }

    // The API rejects tokens whose user does not exist or has another role, so the acting user must be in the database.
    // The first role used by a test acts as UserId, further roles of the same test get their own user.
    protected Guid EnsureActorUser(UserRole role)
    {
        _actorRole ??= role;
        Guid actorId = role == _actorRole ? UserId : _otherActorIds.GetValueOrDefault(role, Guid.NewGuid());
        _otherActorIds.TryAdd(role, actorId);

        using IServiceScope scope = Factory.Services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        UserEntity? user = db.Users.IgnoreQueryFilters().FirstOrDefault(u => u.Id == actorId);
        if (user == null)
        {
            db.Users.Add(new UserEntity
            {
                Id = actorId,
                Username = Guid.NewGuid().ToString(),
                PasswordHash = Guid.NewGuid().ToString(),
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = role
            });
        }
        else
        {
            user.Role = role;
            user.SecurityStamp = JwtTestHelper.TestSecurityStamp;
            user.DeletedAt = null;
        }

        db.SaveChanges();
        return actorId;
    }

    internal async Task WithDbContext(Func<AppDbContext, Task> action)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
    }

    protected async Task<Guid> CreateTenantAsync()
    {
        Guid tenantId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Tenants.Add(new TenantEntity { Id = tenantId, Name = $"Tenant {tenantId}" });
            await db.SaveChangesAsync();
        });
        return tenantId;
    }

    internal async Task WithTenantContext(Guid tenantId, Func<AppDbContext, Task> action)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected T GetService<T>() where T : notnull
    {
        return ScopedServices.GetRequiredService<T>();
    }

    protected HttpClient CreateClient(UserRole role)
    {
        if (role == UserRole.ADMIN)
            return CreateAdminClient();
        if (role == UserRole.USER)
            return CreateUserClient();
        if (role == UserRole.FINANCIAL_MANAGER)
            return CreateFinancialUserClient();

        return CreateClient();
    }

    protected static (HttpClient Client, FakeHttpMessageHandler Handler) BuildHttpClient<T>(T? body)
    {
        FakeHttpMessageHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = body == null
                ? new StringContent("null", Encoding.UTF8, "application/json")
                : JsonContent.Create(body)
        });
        return (new HttpClient(handler), handler);
    }
}
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api;
using UniVerein.Api.Editions;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class TenantContractHost : IAsyncDisposable
{
    private const string Password = "Contract-1234";

    private readonly WebApplicationFactory<Startup> _factory;
    private readonly TestTenantHosts _hosts = new();
    private readonly WebApplicationFactory<Startup> _managed;

    public TenantContractHost(WebApplicationFactory<Startup> factory)
    {
        _factory = factory;
        _managed = factory.WithEdition(Edition.MANAGED, _hosts);
    }

    public IServiceProvider Services => _managed.Services;

    public HttpMessageHandler CreateHandler()
    {
        return _managed.Server.CreateHandler();
    }

    public async Task<ContractTenant> CreateTenantAsync(string name)
    {
        Guid tenantId = Guid.NewGuid();
        Guid adminId = Guid.NewGuid();
        string host = $"{name.ToLowerInvariant()}-{tenantId:N}.example.test";
        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Tenants.Add(new TenantEntity { Id = tenantId, Name = name });
            await db.SaveChangesAsync();
        }

        _hosts.Add(host, tenantId);
        await WithTenantContext(tenantId, async db =>
        {
            db.Users.Add(new UserEntity
            {
                Id = adminId,
                Username = "admin",
                PasswordHash = CryptoService.HashPassword(Password),
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = UserRole.ADMIN
            });
            await db.SaveChangesAsync();
        });
        return new ContractTenant(tenantId, adminId, host, name);
    }

    public HttpClient ClientFor(ContractTenant tenant)
    {
        HttpClient client = _managed.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Host = tenant.Host;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TokenFor(tenant));
        return client;
    }

    public string TokenFor(ContractTenant tenant)
    {
        return JwtTestHelper.CreateToken(_factory.Services.GetRequiredService<IConfiguration>(), tenant.AdminId, "admin", UserRole.ADMIN, tenantId: tenant.TenantId);
    }

    public async Task WithTenantContext(Guid tenantId, Func<AppDbContext, Task> action)
    {
        using IServiceScope scope = _factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public IReadOnlyList<EndpointDescriptor> Endpoints()
    {
        return EndpointInventory.Read(_managed.Services);
    }

    public async ValueTask DisposeAsync()
    {
        await _managed.DisposeAsync();
    }
}

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.Api.Editions;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Security;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.Testing;

internal class TenantContractHost : IAsyncDisposable
{
    private readonly IServiceProvider _root;
    private readonly TestServer _server;
    private readonly Func<WebApplicationFactoryClientOptions, HttpClient> _createClient;
    private readonly IAsyncDisposable _managed;
    private readonly Func<IServiceProvider, Guid, string, Task<string>> _provisionTenant;

    private TenantContractHost(IServiceProvider root, TestServer server, Func<WebApplicationFactoryClientOptions, HttpClient> createClient,
        IAsyncDisposable managed, Func<IServiceProvider, Guid, string, Task<string>> provisionTenant)
    {
        _root = root;
        _server = server;
        _createClient = createClient;
        _managed = managed;
        _provisionTenant = provisionTenant;
    }

    public static TenantContractHost Create<TEntryPoint>(WebApplicationFactory<TEntryPoint> factory, TestTenantHosts hosts,
        Action<IServiceCollection> configureServices, Func<IServiceProvider, Guid, string, Task<string>> provisionTenant)
        where TEntryPoint : class
    {
        WebApplicationFactory<TEntryPoint> managed = factory.WithEdition(Edition.MANAGED, hosts)
            .WithWebHostBuilder(builder => builder.ConfigureServices(configureServices));
        return new TenantContractHost(managed.Services, managed.Server, managed.CreateClient, managed, provisionTenant);
    }

    public IServiceProvider Services => _root;

    public HttpMessageHandler CreateHandler()
    {
        return _server.CreateHandler();
    }

    public async Task<ContractTenant> CreateTenantAsync(string name)
    {
        Guid tenantId = await TenantTestData.CreateTenantAsync(_root, name);
        string host = await _provisionTenant(_root, tenantId, name);
        Guid adminId = await TenantTestData.CreateUserAsync(_root, tenantId, UserRole.ADMIN, "admin");
        return new ContractTenant(tenantId, adminId, host, name);
    }

    public HttpClient ClientFor(ContractTenant tenant)
    {
        HttpClient client = _createClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Host = tenant.Host;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", TokenFor(tenant));
        return client;
    }

    public string TokenFor(ContractTenant tenant)
    {
        return JwtTestHelper.CreateToken(_root.GetRequiredService<IKeyProvider>(), _root.GetRequiredService<IConfiguration>()["Jwt:Issuer"], tenant.AdminId, "admin", UserRole.ADMIN, tenantId: tenant.TenantId);
    }

    public async Task WithTenantContext(Guid tenantId, Func<AppDbContext, Task> action)
    {
        using IServiceScope scope = _root.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public IReadOnlyList<EndpointDescriptor> Endpoints()
    {
        return EndpointInventory.Read(_root);
    }

    public async ValueTask DisposeAsync()
    {
        await _managed.DisposeAsync();
    }
}

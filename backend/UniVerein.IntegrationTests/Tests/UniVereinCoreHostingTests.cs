using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Shouldly;
using UniVerein.Api.Backup;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Hosting;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Storage;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class UniVereinCoreHostingTests : IntegrationTestBase
{
    public UniVereinCoreHostingTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    private static WebApplicationBuilder CreateHost(Action<UniVereinOptions>? configure = null,
        Action<IServiceCollection>? beforeCore = null, Action<IServiceCollection>? afterCore = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = new string('k', 64),
            ["Jwt:Issuer"] = "test"
        });
        beforeCore?.Invoke(builder.Services);
        builder.Services.AddUniVereinCore(builder.Configuration, configure);
        foreach (ServiceDescriptor worker in builder.Services
                     .Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType?.Assembly == typeof(UniVereinOptions).Assembly)
                     .ToList())
            builder.Services.Remove(worker);
        afterCore?.Invoke(builder.Services);
        return builder;
    }

    [Fact]
    public void EveryContractOfTheAbstractions_CanBeResolved()
    {
        // Arrange
        List<Type> contracts = typeof(ITenantContext).Assembly.GetExportedTypes().Where(t => t.IsInterface).ToList();
        using IServiceScope scope = Factory.Services.CreateScope();

        // Act
        List<string> unresolved = contracts.Where(t => scope.ServiceProvider.GetService(t) == null).Select(t => t.Name).ToList();

        // Assert
        contracts.Count.ShouldBeGreaterThanOrEqualTo(13);
        unresolved.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHost_CanReplaceImplementationsBeforeAndAfterTheCore(bool before)
    {
        // Arrange
        IFileStorage storage = Mock.Of<IFileStorage>();
        ITenantResolver resolver = Mock.Of<ITenantResolver>();
        Action<IServiceCollection> replace = services =>
        {
            services.AddSingleton(storage);
            services.AddSingleton(resolver);
        };

        // Act
        await using WebApplication app = CreateHost(beforeCore: before ? replace : null, afterCore: before ? null : replace).Build();
        using IServiceScope scope = app.Services.CreateScope();

        // Assert
        scope.ServiceProvider.GetRequiredService<IFileStorage>().ShouldBeSameAs(storage);
        scope.ServiceProvider.GetRequiredService<ITenantResolver>().ShouldBeSameAs(resolver);
    }

    [Fact]
    public async Task ManagedSetInTheOptions_WithoutATenantResolverOfTheHost_StopsTheStart()
    {
        // Arrange
        await using WebApplication app = CreateHost(o => o.Edition = Edition.MANAGED).Build();

        // Act & Assert
        app.Services.GetRequiredService<IEditionInfo>().Edition.ShouldBe(Edition.MANAGED);
        Should.Throw<InvalidOperationException>(() => app.UseUniVereinCore()).Message.ShouldContain(nameof(ITenantResolver));
    }

    [Fact]
    public async Task TheCallbacks_RunAfterTheTenantResolutionAndCanAddAuthenticationSchemes()
    {
        // Arrange
        Guid? tenantSeenBeforeAuthentication = null;
        bool? authenticatedBeforeAuthentication = null;
        await using WebApplication app = CreateHost(o =>
        {
            o.BeforeAuthentication = pipeline => pipeline.Use((context, next) =>
            {
                tenantSeenBeforeAuthentication = context.GetTenantResolution()?.TenantId;
                authenticatedBeforeAuthentication = context.User.Identity?.IsAuthenticated;
                return next();
            });
            o.ConfigureAuthentication = authentication => authentication.AddCookie("host-scheme");
        }).Build();
        app.UseUniVereinCore();
        app.MapUniVereinCore();
        await app.StartAsync();

        // Act
        await app.GetTestClient().GetAsync("/probe");
        AuthenticationScheme? scheme = await app.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetSchemeAsync("host-scheme");

        // Assert
        tenantSeenBeforeAuthentication.ShouldBe(TenantEntity.DefaultId);
        authenticatedBeforeAuthentication.ShouldBe(false);
        scheme.ShouldNotBeNull();
    }

    [Fact]
    public async Task TheOptions_SwitchFeaturesOffAndMoveTheReceiptStorage()
    {
        // Arrange
        string path = Path.Combine(Path.GetTempPath(), $"uv-receipts-{Guid.NewGuid():N}");
        await using WebApplication app = CreateHost(o =>
        {
            o.ReceiptStoragePath = path;
            o.DisabledFeatures.Add(Feature.BACKUP);
        }).Build();
        IFileStorage storage = app.Services.GetRequiredService<IFileStorage>();
        FileKey key = new(TenantEntity.DefaultId, Guid.NewGuid());

        try
        {
            // Act
            using MemoryStream content = new([1, 2, 3]);
            await storage.SaveAsync(key, content);

            // Assert
            File.Exists(Path.Combine(path, key.FileId.ToString())).ShouldBeTrue();
            IFeatureGate gate = app.Services.GetRequiredService<IFeatureGate>();
            gate.GetState(Feature.BACKUP).ShouldBe(FeatureState.UNAVAILABLE);
            gate.IsAvailable(Feature.VERSION_CHECK).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }
    }
}

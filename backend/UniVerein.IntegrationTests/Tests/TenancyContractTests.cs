using System.Data.Common;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shouldly;
using System.Net;
using UniVerein.Api;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.Editions;
using UniVerein.Api.Extensions;
using UniVerein.Api.Models;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Calendar;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;
using UniVerein.Api.Models.Enums;

namespace UniVerein.IntegrationTests.Tests;

public class TenancyContractTests : IntegrationTestBase
{
    public TenancyContractTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task DefaultResolver_AlwaysReturnsTheDefaultTenantIndependentOfTheHost()
    {
        // Arrange
        DefaultTenantResolver resolver = new();
        DefaultHttpContext context = new();
        context.Request.Host = new HostString("whatever.example.test", 8443);

        // Act
        TenantResolution? resolution = await resolver.ResolveAsync(context);

        // Assert
        resolution.ShouldNotBeNull();
        resolution.TenantId.ShouldBe(TenantEntity.DefaultId);
        resolution.Host.ShouldBeNull();
    }

    [Fact]
    public void TheHost_InManagedWithoutAResolverOfItsOwn_DoesNotStart()
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = Factory.WithEditionOnly(Edition.MANAGED);

        // Act
        Action act = () => factory.CreateClient();

        // Assert
        act.ShouldThrow<Exception>().ToString().ShouldContain(nameof(ITenantResolver));
    }

    [Fact]
    public async Task TheHost_InManagedWithAResolverOfItsOwn_Starts()
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = Factory.WithEdition(Edition.MANAGED);
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Host = "localhost";

        // Act
        HttpResponseMessage response = await client.GetAsync("/auth/password-reset/status");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        factory.Services.CreateScope().ServiceProvider.GetRequiredService<ITenantResolver>().ShouldBeOfType<TestHostTenantResolver>();
    }

    [Fact]
    public void TheContainer_UsesTheDefaultResolverAndTheClientIpInStandalone()
    {
        ScopedServices.GetRequiredService<ITenantResolver>().ShouldBeOfType<DefaultTenantResolver>();
        ScopedServices.GetRequiredService<IRateLimitKeyProvider>().ShouldBeOfType<ClientIpRateLimitKeyProvider>();
        ScopedServices.GetRequiredService<ITenantConnectionInitializer>().ShouldBeOfType<NoOpTenantConnectionInitializer>();
    }

    [Fact]
    public void ClientIpProvider_ReturnsExactlyTheClientIp()
    {
        // Arrange
        DefaultHttpContext context = new();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        context.SetTenantResolution(new TenantResolution(Guid.NewGuid(), "x.example.test"));

        // Act
        string key = new ClientIpRateLimitKeyProvider().GetPartitionKey(context);

        // Assert
        key.ShouldBe("203.0.113.9");
    }

    [Fact]
    public void TenantProvider_SeparatesTheSameIpBetweenTenants()
    {
        // Arrange
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        DefaultHttpContext inFirst = new();
        inFirst.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        inFirst.SetTenantResolution(new TenantResolution(first, "a"));
        DefaultHttpContext inSecond = new();
        inSecond.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.9");
        inSecond.SetTenantResolution(new TenantResolution(second, "b"));
        TenantRateLimitKeyProvider provider = new();

        // Act / Assert
        provider.GetPartitionKey(inFirst).ShouldNotBe(provider.GetPartitionKey(inSecond));
        provider.GetPartitionKey(inFirst).ShouldContain("203.0.113.9");
    }

    [Fact]
    public async Task Enumerator_ListsOnlyTenantsThatAreNotDeleted()
    {
        // Arrange
        Guid kept = await CreateTenantAsync();
        Guid removed = await CreateTenantAsync();
        await WithDbContext(async db =>
        {
            (await db.Tenants.SingleAsync(t => t.Id == removed)).DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        });

        // Act
        IReadOnlyList<Guid> ids = await GetService<ITenantEnumerator>().GetTenantIdsAsync();

        // Assert
        ids.ShouldContain(kept);
        ids.ShouldContain(TenantEntity.DefaultId);
        ids.ShouldNotContain(removed);
    }

    [Fact]
    public async Task ScopeFactory_CreatesScopesBoundToTheTenant()
    {
        // Arrange
        Guid tenantId = await CreateTenantAsync();
        ITenantScopeFactory factory = Factory.Services.GetRequiredService<ITenantScopeFactory>();

        // Act
        using IServiceScope scope = factory.CreateScope(tenantId);

        // Assert
        scope.ServiceProvider.GetRequiredService<ITenantProvider>().TenantId.ShouldBe(tenantId);
    }

    [Fact]
    public async Task ForEachTenant_PutsTheTenantIdOnTheLogEvents()
    {
        // Arrange
        Guid tenantId = await CreateTenantAsync();
        CollectingSink sink = new();
        using Logger logger = new LoggerConfiguration().Enrich.FromLogContext().WriteTo.Sink(sink).CreateLogger();

        // Act
        await Factory.Services.GetRequiredService<IServiceScopeFactory>().ForEachTenantAsync(_ =>
        {
            logger.Information("inside");
            return Task.CompletedTask;
        });
        logger.Information("outside");

        // Assert
        sink.Events.Where(e => e.MessageTemplate.Text == "inside")
            .Select(e => ((ScalarValue)e.Properties["TenantId"]).Value)
            .ShouldContain(tenantId);
        sink.Events.Single(e => e.MessageTemplate.Text == "outside").Properties.ContainsKey("TenantId").ShouldBeFalse();
    }

    [Fact]
    public void HubConnectionTenants_AllowsUnknownConnectionsAndTheOwnTenantOnly()
    {
        // Arrange
        HubConnectionTenants connections = new();
        Guid owner = Guid.NewGuid();
        connections.Register("connection-1", owner);

        // Assert
        connections.IsAllowed("123456789", owner).ShouldBeTrue();
        connections.IsAllowed("connection-1", owner).ShouldBeTrue();
        connections.IsAllowed("connection-1", Guid.NewGuid()).ShouldBeFalse();
        connections.Remove("connection-1");
        connections.IsAllowed("connection-1", Guid.NewGuid()).ShouldBeTrue();
    }

    [Fact]
    public async Task EmailProgressHub_RegistersTheConnectionWithTheTenantOfTheRequest()
    {
        // Arrange
        Guid tenantId = Guid.NewGuid();
        HubConnectionTenants connections = new();
        DefaultHttpContext httpContext = new();
        httpContext.SetTenantResolution(new TenantResolution(tenantId, null));
        Mock<HubCallerContext> context = CreateHubContext("connection-1", httpContext);
        EmailProgressHub hub = new(connections) { Context = context.Object };

        // Act
        await hub.OnConnectedAsync();

        // Assert
        connections.IsAllowed("connection-1", tenantId).ShouldBeTrue();
        connections.IsAllowed("connection-1", TenantEntity.DefaultId).ShouldBeFalse();
        context.Verify(c => c.Abort(), Times.Never);

        await hub.OnDisconnectedAsync(null);
        connections.IsAllowed("connection-1", TenantEntity.DefaultId).ShouldBeTrue();
    }

    [Fact]
    public async Task EmailProgressHub_AbortsAConnectionWithoutAResolvedTenant()
    {
        // Arrange
        HubConnectionTenants connections = new();
        Mock<HubCallerContext> context = CreateHubContext("connection-1", new DefaultHttpContext());
        EmailProgressHub hub = new(connections) { Context = context.Object };

        // Act
        await hub.OnConnectedAsync();

        // Assert
        context.Verify(c => c.Abort(), Times.Once);
        connections.IsAllowed("connection-1", Guid.NewGuid()).ShouldBeTrue();
    }

    private static Mock<HubCallerContext> CreateHubContext(string connectionId, HttpContext httpContext)
    {
        Mock<IHttpContextFeature> feature = new();
        feature.Setup(f => f.HttpContext).Returns(httpContext);
        FeatureCollection features = new();
        features.Set(feature.Object);

        Mock<HubCallerContext> context = new();
        context.Setup(c => c.ConnectionId).Returns(connectionId);
        context.Setup(c => c.Features).Returns(features);
        return context;
    }

    [Fact]
    public async Task MailService_SendsProgressOnlyToConnectionsOfItsOwnTenant()
    {
        // Arrange
        CryptoService crypto = GetService<CryptoService>();
        await WithDbContext(async db =>
        {
            await db.MailSettings.AddAsync(new MailSettingsEntity
            {
                SmtpServer = "localhost",
                Port = 2599,
                ImapServer = "localhost",
                ImapPort = 2599,
                Username = "test",
                Password = crypto.Encrypt("test"),
                FromMail = "noreply@test.de",
                EnableSsl = false
            });
            await db.SaveChangesAsync();
        });
        Mock<ISingleClientProxy> proxy = new();
        proxy.Setup(p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        Mock<IHubClients> clients = new();
        clients.Setup(c => c.Client(It.IsAny<string>())).Returns(proxy.Object);
        Mock<IHubContext<EmailProgressHub>> hub = new();
        hub.Setup(h => h.Clients).Returns(clients.Object);
        HubConnectionTenants connections = new();
        connections.Register("foreign", Guid.NewGuid());
        connections.Register("own", TenantEntity.DefaultId);

        // Act
        await WithDbContext(async db =>
        {
            MailService mail = new(new TenantRepository(db), crypto, hub.Object, new FakeImapClient(), connections);
            await mail.SendEmailsAsync([], new EmailRequest { Subject = "s", HtmlBody = "b" }, "foreign");
            await mail.SendEmailsAsync([], new EmailRequest { Subject = "s", HtmlBody = "b" }, "own");
            await mail.SendEmailsAsync([], new EmailRequest { Subject = "s", HtmlBody = "b" }, "123456789");
        });

        // Assert
        clients.Verify(c => c.Client("foreign"), Times.Never);
        clients.Verify(c => c.Client("own"), Times.Once);
        clients.Verify(c => c.Client("123456789"), Times.Once);
    }

    [Fact]
    public void CalendarMailQueue_CanCapTheJobsPerTenantWithoutChangingTheDefault()
    {
        // Arrange
        MutableFakeTimeProvider time = new();
        CalendarMailQueue capped = new(time, maxJobsPerTenant: 3);
        CalendarMailQueue uncapped = new(time);
        Guid tenant = Guid.NewGuid();
        Guid otherTenant = Guid.NewGuid();

        CalendarMailJob Job(Guid tenantId) => new([Guid.NewGuid()], UserSettingType.CALENDAR_CHANGE_EMAIL, new EmailRequest(),
            Guid.NewGuid(), tenantId);

        // Act
        bool[] cappedResults = Enumerable.Range(0, 5).Select(_ => capped.Enqueue(Job(tenant))).ToArray();
        bool otherTenantResult = capped.Enqueue(Job(otherTenant));
        int uncappedAccepted = Enumerable.Range(0, 40).Count(_ => uncapped.Enqueue(Job(tenant)));
        time.SetUtcNow(time.GetUtcNow() + CalendarMailQueue.MailLimitWindow + TimeSpan.FromSeconds(1));
        bool afterWindow = capped.Enqueue(Job(tenant));

        // Assert
        cappedResults.ShouldBe([true, true, true, false, false]);
        otherTenantResult.ShouldBeTrue();
        uncappedAccepted.ShouldBe(40);
        afterWindow.ShouldBeTrue();
    }

    [Fact]
    public void CalendarMailQueue_KeepsTheLimitPerActorInsideATenant()
    {
        // Arrange
        CalendarMailQueue queue = new(new MutableFakeTimeProvider(), maxJobsPerTenant: 1000);
        Guid actor = Guid.NewGuid();
        Guid tenant = Guid.NewGuid();

        // Act
        int accepted = Enumerable.Range(0, CalendarMailQueue.MaxJobsPerActor + 5).Count(_ =>
            queue.Enqueue(new CalendarMailJob([Guid.NewGuid()], UserSettingType.CALENDAR_CHANGE_EMAIL, new EmailRequest(), actor, tenant)));

        // Assert
        accepted.ShouldBe(CalendarMailQueue.MaxJobsPerActor);
    }

    [Fact]
    public void TheLockoutTrackers_KeepTheTenantInTheirKeys()
    {
        // Arrange
        LoginAttemptTracker attempts = new(new MutableFakeTimeProvider());
        Guid tenantA = Guid.NewGuid();
        Guid tenantB = Guid.NewGuid();

        // Act
        for (int i = 0; i < 5; i++)
            attempts.RegisterFailure($"{tenantA}|admin", "203.0.113.9");

        // Assert
        attempts.GetRemainingLockout($"{tenantA}|admin", "203.0.113.9").ShouldNotBeNull();
        attempts.GetRemainingLockout($"{tenantB}|admin", "203.0.113.9").ShouldBeNull();
    }

    [Fact]
    public void ThePasswordHasher_IsOneInstanceForAllTenants()
    {
        // Arrange
        using IServiceScope first = Factory.Services.CreateScope();
        using IServiceScope second = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(Guid.NewGuid());

        // Assert
        second.ServiceProvider.GetRequiredService<UniVereinPasswordHasher>()
            .ShouldBeSameAs(first.ServiceProvider.GetRequiredService<UniVereinPasswordHasher>());
    }

    [Fact]
    public async Task ConnectionInterceptor_PassesTheTenantToTheInitializerWhenAConnectionOpens()
    {
        // Arrange
        Guid tenantId = Guid.NewGuid();
        RecordingInitializer initializer = new();
        TenantConnectionInterceptor interceptor = new(initializer, new FixedTenant(tenantId));
        await using SqliteConnection connection = new("Data Source=:memory:");
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptor)
            .Options;

        // Act
        await using (AppDbContext db = new(options, TimeProvider.System))
            await db.Database.OpenConnectionAsync();

        // Assert
        initializer.Calls.ShouldBe([tenantId]);
    }
}

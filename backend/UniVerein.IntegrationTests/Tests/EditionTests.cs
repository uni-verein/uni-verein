using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Editions;
using UniVerein.Api.Exceptions;
using UniVerein.Api.Extensions;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;
using UniVerein.Api.Models.Enums;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class EditionTests : IntegrationTestBase
{
    public EditionTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Theory]
    [InlineData(null, null, Edition.STANDALONE)]
    [InlineData("", "", Edition.STANDALONE)]
    [InlineData("Standalone", null, Edition.STANDALONE)]
    [InlineData("standalone", "false", Edition.STANDALONE)]
    [InlineData(null, "false", Edition.STANDALONE)]
    [InlineData(null, "0", Edition.STANDALONE)]
    [InlineData(null, "off", Edition.STANDALONE)]
    [InlineData(null, "true", Edition.DEMO)]
    [InlineData(null, "1", Edition.DEMO)]
    [InlineData(null, "yes", Edition.DEMO)]
    [InlineData(null, "on", Edition.DEMO)]
    [InlineData(null, "nonsense", Edition.DEMO)]
    [InlineData("Standalone", "true", Edition.DEMO)]
    [InlineData("Demo", null, Edition.DEMO)]
    [InlineData(" demo ", null, Edition.DEMO)]
    public void EditionInfo_FromConfiguration_KeepsTheBehaviorOfTheDemoSwitch(string? edition, string? demo, Edition expected)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [EditionInfo.ConfigKey] = edition,
                [DemoMode.ConfigKey] = demo
            })
            .Build();

        // Act
        EditionInfo info = EditionInfo.FromConfiguration(configuration);

        // Assert
        info.Edition.ShouldBe(expected);
    }

    [Theory]
    [InlineData("Managed", null)]
    [InlineData("managed", "false")]
    [InlineData(" MANAGED ", "true")]
    public void EditionInfo_FromConfiguration_CannotSelectManaged(string edition, string? demo)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [EditionInfo.ConfigKey] = edition,
                [DemoMode.ConfigKey] = demo
            })
            .Build();

        // Act
        Action act = () => EditionInfo.FromConfiguration(configuration);

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("set in code");
    }

    [Theory]
    [InlineData("Standalone")]
    [InlineData("Demo")]
    [InlineData("")]
    [InlineData(null)]
    public void AddEditions_WithTheEditionFromCode_IgnoresTheConfiguration(string? configured)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [EditionInfo.ConfigKey] = configured,
                [DemoMode.ConfigKey] = "true"
            })
            .Build();
        ServiceCollection services = new();
        services.AddSingleton(configuration);
        services.AddEditions(new EditionInfo(Edition.MANAGED));

        // Act
        using ServiceProvider provider = services.BuildServiceProvider();

        // Assert
        provider.GetRequiredService<IEditionInfo>().Edition.ShouldBe(Edition.MANAGED);
        provider.GetRequiredService<IFeatureGate>().IsAvailable(Feature.BACKUP).ShouldBeFalse();
    }

    [Fact]
    public void TheHost_WithEditionManagedInTheConfiguration_DoesNotStart()
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting(EditionInfo.ConfigKey, nameof(Edition.MANAGED)));

        // Act
        Action act = () => factory.CreateClient();

        // Assert
        Exception exception = act.ShouldThrow<Exception>();
        exception.ToString().ShouldContain("set in code");
    }

    [Theory]
    [InlineData("Enterprise")]
    [InlineData("3")]
    [InlineData("-1")]
    public void EditionInfo_FromConfiguration_RejectsUnknownEditions(string edition)
    {
        // Arrange
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [EditionInfo.ConfigKey] = edition })
            .Build();

        // Act
        Action act = () => EditionInfo.FromConfiguration(configuration);

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain(EditionInfo.ConfigKey);
    }

    [Theory]
    [InlineData(Edition.STANDALONE, Feature.BACKUP, FeatureState.AVAILABLE)]
    [InlineData(Edition.STANDALONE, Feature.VERSION_CHECK, FeatureState.AVAILABLE)]
    [InlineData(Edition.DEMO, Feature.BACKUP, FeatureState.DISABLED_IN_DEMO)]
    [InlineData(Edition.DEMO, Feature.VERSION_CHECK, FeatureState.AVAILABLE)]
    [InlineData(Edition.MANAGED, Feature.BACKUP, FeatureState.UNAVAILABLE)]
    [InlineData(Edition.MANAGED, Feature.VERSION_CHECK, FeatureState.UNAVAILABLE)]
    public void FeatureGate_ResolvesTheStateOfEveryFeatureForEveryEdition(Edition edition, Feature feature, FeatureState expected)
    {
        // Arrange
        FeatureGate gate = new(new EditionInfo(edition));

        // Act
        FeatureState state = gate.GetState(feature);

        // Assert
        state.ShouldBe(expected);
        gate.IsAvailable(feature).ShouldBe(expected == FeatureState.AVAILABLE);
    }

    [Theory]
    [InlineData(Edition.STANDALONE, new[] { "BACKUP", "VERSION_CHECK" })]
    [InlineData(Edition.DEMO, new[] { "BACKUP", "VERSION_CHECK" })]
    [InlineData(Edition.MANAGED, new string[0])]
    public void FeatureGate_ListsTheOfferedCapabilities(Edition edition, string[] expected)
    {
        FeatureGate gate = new(new EditionInfo(edition));

        gate.GetCapabilities().ShouldBe(expected);
    }

    [Fact]
    public void ControllersWithAFeature_AreMarkedWithTheFeatureOfTheirEdition()
    {
        typeof(UniVerein.Api.Controllers.BackupController)
            .GetCustomAttributes(typeof(RequiresFeatureAttribute), inherit: false)
            .Cast<RequiresFeatureAttribute>().Single().Feature.ShouldBe(Feature.BACKUP);
        typeof(UniVerein.Api.Controllers.TwoFactorController)
            .GetCustomAttributes(typeof(DisabledInDemoAttribute), inherit: false).Length.ShouldBe(1);
        typeof(UniVerein.Api.Controllers.TwoFactorController)
            .GetCustomAttributes(typeof(RequiresFeatureAttribute), inherit: false).ShouldBeEmpty();
    }

    [Fact]
    public void TwoFactor_IsNotAFeatureOfTheEditions()
    {
        Enum.GetNames<Feature>().ShouldBe(["BACKUP", "VERSION_CHECK"]);
    }

    [Theory]
    [InlineData(Edition.STANDALONE)]
    [InlineData(Edition.MANAGED)]
    public async Task TwoFactor_IsAvailableOutsideTheDemo(Edition edition)
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = CreateFactory(edition);

        // Act
        HttpResponseMessage response = await CreateAdminClient(factory).PostAsync("/users/account/2fa/setup", null);

        // Assert
        response.StatusCode.ShouldNotBe(HttpStatusCode.Forbidden);
        response.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Standalone_OffersAllCapabilitiesAndIsNotADemo()
    {
        // Arrange
        await CreateWebPageConfigAsync();
        HttpClient client = CreateClient();

        // Act
        WebPageConfigResult? config = await client.GetFromJsonAsync<WebPageConfigResult>("/web-page-config");

        // Assert
        config.ShouldNotBeNull();
        config.Demo.ShouldBeFalse();
        config.Capabilities.ShouldBe(["BACKUP", "VERSION_CHECK"]);
    }

    [Fact]
    public async Task Demo_KeepsTheDemoFlagAndStillOffersTheBackupPage()
    {
        // Arrange
        await CreateWebPageConfigAsync();
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.DEMO);

        // Act
        WebPageConfigResult? config = await factory.CreateClient().GetFromJsonAsync<WebPageConfigResult>("/web-page-config");

        // Assert
        config.ShouldNotBeNull();
        config.Demo.ShouldBeTrue();
        config.Capabilities.ShouldContain("BACKUP");
    }

    [Theory]
    [InlineData("/backup")]
    [InlineData("/backup?full=true")]
    public async Task Demo_AnswersTheBackupWithForbiddenAndTheDemoErrorCode(string url)
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.DEMO);

        // Act
        HttpResponseMessage response = await CreateAdminClient(factory).GetAsync(url);
        ErrorDetailsResult? error = await response.Content.ReadFromJsonAsync<ErrorDetailsResult>();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        error.ShouldNotBeNull();
        error.ErrorCode.ShouldBe(ApiErrorCodes.DEMO_MODE_DISABLED);
    }

    [Fact]
    public async Task Demo_AnswersTwoFactorWithForbiddenAndTheDemoErrorCode()
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.DEMO);

        // Act
        HttpResponseMessage response = await CreateAdminClient(factory).PostAsync("/users/account/2fa/setup", null);
        ErrorDetailsResult? error = await response.Content.ReadFromJsonAsync<ErrorDetailsResult>();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        error.ShouldNotBeNull();
        error.ErrorCode.ShouldBe(ApiErrorCodes.DEMO_MODE_DISABLED);
    }

    [Theory]
    [InlineData("GET", "/backup")]
    [InlineData("GET", "/backup?full=true")]
    [InlineData("POST", "/backup/restore")]
    public async Task Managed_DoesNotMapTheBackupEndpoints(string method, string url)
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.MANAGED);
        HttpClient client = CreateAdminClient(factory);
        using HttpRequestMessage request = new(new HttpMethod(method), url);
        if (method == "POST")
        {
            MultipartFormDataContent content = new();
            content.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "file", "backup.sql");
            request.Content = content;
        }

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Managed_HidesTheBackupAndTheVersionCheckFromTheCapabilities()
    {
        // Arrange
        await CreateWebPageConfigAsync();
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.MANAGED);

        // Act
        WebPageConfigResult? config = await factory.CreateClient().GetFromJsonAsync<WebPageConfigResult>("/web-page-config");

        // Assert
        config.ShouldNotBeNull();
        config.Demo.ShouldBeFalse();
        config.Capabilities.ShouldBeEmpty();
    }

    [Fact]
    public async Task Managed_AnswersTheVersionCheckNotificationWithNotFound()
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.MANAGED);

        // Act
        HttpResponseMessage response = await CreateAdminClient(factory).GetAsync("/notifications/firmware-update");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Managed_StillServesTheOtherEndpoints()
    {
        // Arrange
        using WebApplicationFactory<Startup> factory = CreateFactory(Edition.MANAGED);

        // Act
        HttpResponseMessage response = await CreateAdminClient(factory).GetAsync("/notifications/unread-count");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Standalone_StillServesTheBackupToAdmins()
    {
        // Act
        HttpResponseMessage response = await CreateAdminClient().GetAsync("/backup");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private WebApplicationFactory<Startup> CreateFactory(Edition edition)
    {
        return edition == Edition.MANAGED
            ? Factory.WithEdition(edition)
            : Factory.WithWebHostBuilder(builder => builder.UseSetting(EditionInfo.ConfigKey, edition.ToString()));
    }

    private HttpClient CreateAdminClient(WebApplicationFactory<Startup> factory)
    {
        IConfiguration configuration = factory.Services.GetRequiredService<IConfiguration>();
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        }).AsAdmin(configuration, EnsureActorUser(UserRole.ADMIN));
    }

    private async Task CreateWebPageConfigAsync()
    {
        await WithDbContext(async db =>
        {
            db.WebPageConfigs.RemoveRange(db.WebPageConfigs.AsQueryable());
            await db.WebPageConfigs.AddAsync(new WebPageConfigEntity { PageName = "Club", Logo = "" });
            await db.ForceSaveChangesAsync();
        });
    }
}

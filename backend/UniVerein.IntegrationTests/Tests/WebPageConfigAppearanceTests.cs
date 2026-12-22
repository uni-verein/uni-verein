using System.Net;
using System.Net.Http.Json;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class WebPageConfigAppearanceTests : IntegrationTestBase
{
    public WebPageConfigAppearanceTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    public override async Task InitializeAsync()
    {
        await ResetConfigAsync(createConfig: true);
    }

    public override async Task DisposeAsync()
    {
        await ResetConfigAsync(createConfig: false);
    }

    [Fact]
    public async Task Get_WithoutAppearance_ReturnsNoColors()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        WebPageConfigResult? result = await client.GetFromJsonAsync<WebPageConfigResult>("/web-page-config");

        // Assert
        result.ShouldNotBeNull();
        result.PrimaryColor.ShouldBeNull();
        result.SidebarColor.ShouldBeNull();
    }

    [Fact]
    public async Task Put_WithoutToken_Unauthorized()
    {
        // Arrange
        HttpClient client = CreateClient();

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task Put_NonAdmin_Forbidden(UserRole role)
    {
        // Arrange
        HttpClient client = CreateClient(role);

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Put_SavesColorsAndAnonymousGetReturnsThem()
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest
        {
            PrimaryColor = "#0F766E",
            SidebarColor = "#101C3B"
        });
        WebPageConfigResult? loaded = await CreateClient().GetFromJsonAsync<WebPageConfigResult>("/web-page-config");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        loaded.ShouldNotBeNull();
        loaded.PageName.ShouldBe("Club");
        loaded.PrimaryColor.ShouldBe("#0f766e");
        loaded.SidebarColor.ShouldBe("#101c3b");
    }

    [Fact]
    public async Task Put_NullSidebarColor_ReturnsToAutomatic()
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);
        await admin.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest
        {
            PrimaryColor = "#2f55c4",
            SidebarColor = "#101c3b"
        });

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { PrimaryColor = "#2f55c4" });
        WebPageConfigResult? result = await response.Content.ReadFromJsonAsync<WebPageConfigResult>();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.PrimaryColor.ShouldBe("#2f55c4");
        result.SidebarColor.ShouldBeNull();
    }

    [Fact]
    public async Task Put_NullColors_ResetsToDefaults()
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);
        await admin.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest
        {
            PrimaryColor = "#a32d4a",
            SidebarColor = "#101c3b"
        });

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest());
        WebPageConfigResult? result = await response.Content.ReadFromJsonAsync<WebPageConfigResult>();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.PrimaryColor.ShouldBeNull();
    }

    [Theory]
    [InlineData("blue")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("2f55c4")]
    [InlineData("#gggggg")]
    [InlineData("#2f55c4\n")]
    [InlineData("#2f55c4 ")]
    [InlineData(" #2f55c4")]
    [InlineData("#2f55c4;background:url(https://evil.example)")]
    [InlineData("#2f55c4</style><script>alert(1)</script>")]
    [InlineData("red")]
    [InlineData("rgb(1,2,3)")]
    [InlineData("#２f55c4")]
    [InlineData("")]
    public async Task Put_InvalidPrimaryColor_BadRequest(string color)
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { PrimaryColor = color });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await WithDbContext(async db => (await db.WebPageConfigs.SingleAsync()).PrimaryColor.ShouldBeNull());
    }

    [Theory]
    [InlineData("navy")]
    [InlineData("#101c3b\n")]
    [InlineData("#101c3b;position:fixed")]
    [InlineData("url(https://evil.example)")]
    public async Task Put_InvalidSidebarColor_BadRequest(string color)
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { SidebarColor = color });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("#ffe680")]
    [InlineData("#ffffff")]
    [InlineData("#ffff00")]
    [InlineData("#a0a0a0")]
    public async Task Put_PrimaryColorTooLightForWhiteText_BadRequestAndNothingStored(string color)
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { PrimaryColor = color });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await WithDbContext(async db => (await db.WebPageConfigs.SingleAsync()).PrimaryColor.ShouldBeNull());
    }

    [Theory]
    [InlineData("#2f55c4")]
    [InlineData("#0f766e")]
    [InlineData("#2f7a3d")]
    [InlineData("#a32d4a")]
    [InlineData("#6a45c9")]
    [InlineData("#b8420f")]
    public async Task Put_PresetColors_AreAccepted(string color)
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { PrimaryColor = color });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("#808080")]
    [InlineData("#7a7a7a")]
    public async Task Put_SidebarMidTone_BadRequest(string color)
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { SidebarColor = color });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("#f4efe4")]
    [InlineData("#101c3b")]
    [InlineData("#7a1f2b")]
    [InlineData("#ffffff")]
    public async Task Put_ReadableSidebarColors_AreAccepted(string color)
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { SidebarColor = color });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Put_WithoutSavedConfig_UnprocessableEntity()
    {
        // Arrange
        await ResetConfigAsync(createConfig: false);
        HttpClient admin = CreateClient(UserRole.ADMIN);

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config/appearance",
            new AppearanceRequest { PrimaryColor = "#2f55c4" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task PutClubSettings_KeepsAppearance()
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);
        await admin.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest
        {
            PrimaryColor = "#6a45c9",
            SidebarColor = "#101c3b"
        });

        // Act
        HttpResponseMessage response = await admin.PutAsJsonAsync("/web-page-config",
            new WebPageConfigRequest { PageName = "Renamed" });
        WebPageConfigResult? result = await response.Content.ReadFromJsonAsync<WebPageConfigResult>();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.PageName.ShouldBe("Renamed");
        result.PrimaryColor.ShouldBe("#6a45c9");
        result.SidebarColor.ShouldBe("#101c3b");
    }

    [Fact]
    public async Task DeleteThenRecreate_StartsWithDefaultColors()
    {
        // Arrange
        HttpClient admin = CreateClient(UserRole.ADMIN);
        HttpResponseMessage saved = await admin.PutAsJsonAsync("/web-page-config/appearance", new AppearanceRequest
        {
            PrimaryColor = "#a32d4a",
            SidebarColor = "#101c3b"
        });
        WebPageConfigResult? config = await saved.Content.ReadFromJsonAsync<WebPageConfigResult>();
        config.ShouldNotBeNull();

        // Act
        HttpResponseMessage deleted = await admin.DeleteAsync($"/web-page-config/{config.Id}");
        HttpResponseMessage recreated = await admin.PutAsJsonAsync("/web-page-config",
            new WebPageConfigRequest { PageName = "Club" });
        WebPageConfigResult? result = await recreated.Content.ReadFromJsonAsync<WebPageConfigResult>();

        // Assert
        deleted.StatusCode.ShouldBe(HttpStatusCode.OK);
        recreated.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.ShouldNotBeNull();
        result.PrimaryColor.ShouldBeNull();
        result.SidebarColor.ShouldBeNull();
    }

    private async Task ResetConfigAsync(bool createConfig)
    {
        await WithDbContext(async db =>
        {
            db.EnrollFormSettings.RemoveRange(db.EnrollFormSettings.AsQueryable());
            db.WebPageConfigs.RemoveRange(db.WebPageConfigs.AsQueryable());
            if (createConfig)
                await db.WebPageConfigs.AddAsync(new WebPageConfigEntity { PageName = "Club", Logo = "" });
            await db.ForceSaveChangesAsync();
        });
    }
}

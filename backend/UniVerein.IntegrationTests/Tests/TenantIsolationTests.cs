using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.ApiResults.Calendar;
using UniVerein.Api.ApiResults.Receipt;
using UniVerein.Api.Editions;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Accounts;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;
using UniVerein.Api.Models.Enums;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class TenantIsolationTests : IntegrationTestBase
{
    private const string HostA = "a.example.test";
    private const string HostB = "b.example.test";
    private const string PasswordA = "Password-A-1234";
    private const string PasswordB = "Password-B-1234";

    private static readonly byte[] MinimalPdfBytes = Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");

    private readonly TestTenantHosts _hosts = new();
    private WebApplicationFactory<Program> _managed = null!;
    private TenantSeed _a = null!;
    private TenantSeed _b = null!;

    public TenantIsolationTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _managed = Factory.WithEdition(Edition.MANAGED, _hosts);
        _a = await CreateTenantAsync(HostA, "Club A", PasswordA);
        _b = await CreateTenantAsync(HostB, "Club B", PasswordB);
    }

    public override async Task DisposeAsync()
    {
        await _managed.DisposeAsync();
        await base.DisposeAsync();
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("a.example.test")]
    [InlineData("203.0.113.7:8095")]
    [InlineData("anything.invalid")]
    public async Task Standalone_ServesTheDefaultTenantForAnyHostHeader(string host)
    {
        // Arrange
        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Host = host;

        // Act
        HttpResponseMessage response = await client.GetAsync("/setup/status");
        HttpResponseMessage login = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = "admin", Password = "Test1234!" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("GET", "/setup/status")]
    [InlineData("GET", "/web-page-config")]
    [InlineData("POST", "/auth/login")]
    [InlineData("GET", "/calendar/feed/anything.ics")]
    [InlineData("GET", "/enroll/embed.js")]
    public async Task Managed_AnUnknownHost_IsAnsweredWithNotFound(string method, string url)
    {
        // Arrange
        HttpClient client = ManagedClient("unknown.example.test");

        // Act
        HttpResponseMessage response = method == "POST"
            ? await client.PostAsJsonAsync(url, new LoginRequest { Username = "admin", Password = PasswordA })
            : await client.GetAsync(url);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Managed_TheHealthCheckAnswersWithoutATenant()
    {
        HttpResponseMessage response = await ManagedClient("localhost").GetAsync("/health");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("A.Example.Test", "Club A")]
    [InlineData("a.example.test.", "Club A")]
    [InlineData("b.example.test:8443", "Club B")]
    public async Task Managed_ResolvesTheHostCaseInsensitivelyAndWithoutThePort(string host, string expectedPageName)
    {
        // Act
        HttpResponseMessage response = await ManagedClient(host).GetAsync("/web-page-config");
        WebPageConfigResult? config = await response.Content.ReadFromJsonAsync<WebPageConfigResult>();

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        config.ShouldNotBeNull();
        config.PageName.ShouldBe(expectedPageName);
    }

    [Fact]
    public async Task Managed_ADeletedTenant_IsNoLongerResolved()
    {
        // Arrange
        await WithDbContext(async db =>
        {
            TenantEntity tenant = await db.Tenants.SingleAsync(t => t.Id == _b.TenantId);
            tenant.DeletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage response = await ManagedClient(HostB).GetAsync("/web-page-config");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Managed_TheLoginWorksOnlyInTheTenantOfTheHost()
    {
        // Arrange
        LoginRequest withPasswordA = new() { Username = "admin", Password = PasswordA };
        LoginRequest withPasswordB = new() { Username = "admin", Password = PasswordB };

        // Act
        HttpResponseMessage aInA = await ManagedClient(HostA).PostAsJsonAsync("/auth/login", withPasswordA);
        HttpResponseMessage aInB = await ManagedClient(HostB).PostAsJsonAsync("/auth/login", withPasswordA);
        HttpResponseMessage bInB = await ManagedClient(HostB).PostAsJsonAsync("/auth/login", withPasswordB);
        HttpResponseMessage bInA = await ManagedClient(HostA).PostAsJsonAsync("/auth/login", withPasswordB);

        // Assert
        aInA.StatusCode.ShouldBe(HttpStatusCode.OK);
        bInB.StatusCode.ShouldBe(HttpStatusCode.OK);
        aInB.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        bInA.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Managed_ATokenOfOneTenantIsRejectedOnTheHostOfAnother()
    {
        // Arrange
        string token = TokenFor(_a);

        // Act
        HttpResponseMessage inA = await ManagedClient(HostA).WithBearerToken(token).GetAsync("/auth/me");
        HttpResponseMessage inB = await ManagedClient(HostB).WithBearerToken(token).GetAsync("/auth/me");

        // Assert
        inA.StatusCode.ShouldBe(HttpStatusCode.OK);
        inB.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(false, false, HttpStatusCode.OK)]
    [InlineData(true, false, HttpStatusCode.Unauthorized)]
    [InlineData(false, true, HttpStatusCode.Unauthorized)]
    public async Task Managed_ATokenMustBeSignedAndAddressedForTheTenantOfTheHost(bool signedWithOtherKey,
        bool addressedToOtherTenant, HttpStatusCode expected)
    {
        // Arrange
        string token = JwtTestHelper.CreateToken(GetService<IConfiguration>(), _a.AdminId, "admin", UserRole.ADMIN,
            tenantId: _a.TenantId,
            signingTenantId: signedWithOtherKey ? _b.TenantId : null,
            audienceTenantId: addressedToOtherTenant ? _b.TenantId : null);

        // Act
        HttpResponseMessage response = await ManagedClient(HostA).WithBearerToken(token).GetAsync("/auth/me");

        // Assert
        response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task Managed_ATokenThatClaimsAnotherTenantIsRejectedEvenWithItsOwnValidSignature()
    {
        // Arrange
        string token = JwtTestHelper.CreateToken(GetService<IConfiguration>(), _b.AdminId, "admin", UserRole.ADMIN,
            tenantId: _b.TenantId);

        // Act
        HttpResponseMessage inB = await ManagedClient(HostB).WithBearerToken(token).GetAsync("/auth/me");
        HttpResponseMessage inA = await ManagedClient(HostA).WithBearerToken(token).GetAsync("/auth/me");

        // Assert
        inB.StatusCode.ShouldBe(HttpStatusCode.OK);
        inA.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Managed_TheTokenOfALoginIsOnlyValidInTheTenantThatIssuedIt()
    {
        // Arrange
        HttpResponseMessage login = await ManagedClient(HostA).PostAsJsonAsync("/auth/login",
            new LoginRequest { Username = "admin", Password = PasswordA });
        string token = (await login.Content.ReadFromJsonAsync<LoginApiResult>())!.Token;

        // Act
        HttpResponseMessage inA = await ManagedClient(HostA).WithBearerToken(token).GetAsync("/auth/me");
        HttpResponseMessage inB = await ManagedClient(HostB).WithBearerToken(token).GetAsync("/auth/me");

        // Assert
        inA.StatusCode.ShouldBe(HttpStatusCode.OK);
        inB.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(HostA, PasswordA)]
    [InlineData(HostB, PasswordB)]
    public async Task Managed_TheSessionCookieBelongsToTheHostOnly(string host, string password)
    {
        // Act
        HttpResponseMessage login = await ManagedClient(host).PostAsJsonAsync("/auth/login",
            new LoginRequest { Username = "admin", Password = password });

        // Assert
        string cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("uv_auth=", StringComparison.Ordinal));
        cookie.ShouldNotContain("domain=", Case.Insensitive);
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
    }

    [Fact]
    public async Task Managed_ACalendarFeedLinksToTheHostOfItsOwnTenant()
    {
        // Arrange
        string pathA = await CreateFeedWithEventAsync(_a, HostA, "https://stored.example.org");
        string pathB = await CreateFeedWithEventAsync(_b, HostB, null);

        // Act
        string icsA = Unfold(await ManagedClient(HostA).GetStringAsync(pathA));
        string icsB = Unfold(await ManagedClient(HostB).GetStringAsync(pathB));

        // Assert
        icsA.ShouldContain($"https://{HostA}/?page=calendar&event=");
        icsA.ShouldNotContain("stored.example.org");
        icsA.ShouldNotContain(HostB);
        icsB.ShouldContain($"https://{HostB}/?page=calendar&event=");
        icsB.ShouldNotContain(HostA);
    }

    [Fact]
    public async Task WithoutARequest_EachTenantResolvesTheBaseUrlItStored()
    {
        // Arrange
        await WithTenantContext(_a.TenantId, async db =>
        {
            (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl = "https://club-a.example.org/";
            await db.SaveChangesAsync();
        });
        await WithTenantContext(_b.TenantId, async db =>
        {
            (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl = "https://club-b.example.org";
            await db.SaveChangesAsync();
        });

        // Act
        string? forA = await ResolveBaseUrlAsync(_a.TenantId);
        string? forB = await ResolveBaseUrlAsync(_b.TenantId);

        // Assert
        forA.ShouldBe("https://club-a.example.org");
        forB.ShouldBe("https://club-b.example.org");
    }

    [Fact]
    public async Task WithoutARequest_ATenantWithoutAStoredBaseUrlGetsNoLinkAtAll()
    {
        // Arrange
        await WithTenantContext(_a.TenantId, async db =>
        {
            (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl = "https://club-a.example.org";
            await db.SaveChangesAsync();
        });

        // Act
        string? forB = await ResolveBaseUrlAsync(_b.TenantId);

        // Assert
        forB.ShouldBeNull();
    }

    [Fact]
    public async Task Managed_AFeedTokenWorksOnlyInItsTenant()
    {
        // Arrange
        HttpResponseMessage created = await ManagedClient(HostA).WithBearerToken(TokenFor(_a)).PostAsync("/calendar/feed/token", null);
        string path = (await created.Content.ReadFromJsonAsync<CalendarFeedTokenResult>())!.Path;

        // Act
        HttpResponseMessage inA = await ManagedClient(HostA).GetAsync(path);
        HttpResponseMessage inB = await ManagedClient(HostB).GetAsync(path);

        // Assert
        created.StatusCode.ShouldBe(HttpStatusCode.OK);
        inA.StatusCode.ShouldBe(HttpStatusCode.OK);
        inB.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Managed_ReceiptFilesDoNotCrossTenants()
    {
        // Arrange
        ReceiptResult receipt = await CreateReceiptWithFileAsync(ManagedClient(HostA).WithBearerToken(TokenFor(_a)));
        Guid fileId = receipt.Files.Single().Id;
        string url = $"/receipts/{receipt.Id}/files/{fileId}";

        try
        {
            // Act
            HttpResponseMessage inA = await ManagedClient(HostA).WithBearerToken(TokenFor(_a)).GetAsync(url);
            HttpResponseMessage inB = await ManagedClient(HostB).WithBearerToken(TokenFor(_b)).GetAsync(url);
            HttpResponseMessage listInB = await ManagedClient(HostB).WithBearerToken(TokenFor(_b)).GetAsync("/receipts");
            HttpResponseMessage deleteInB = await ManagedClient(HostB).WithBearerToken(TokenFor(_b)).DeleteAsync($"/receipts/{receipt.Id}/hard");

            // Assert
            inA.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await inA.Content.ReadAsByteArrayAsync()).ShouldBe(MinimalPdfBytes);
            inB.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await listInB.Content.ReadAsStringAsync()).ShouldNotContain(receipt.Id.ToString());
            deleteInB.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            await WithDbContext(async db =>
            {
                ReceiptFileEntity stored = await db.ReceiptFiles.IgnoreQueryFilters().SingleAsync(f => f.Id == fileId);
                stored.TenantId.ShouldBe(_a.TenantId);
            });
        }
        finally
        {
            await ManagedClient(HostA).WithBearerToken(TokenFor(_a)).DeleteAsync($"/receipts/{receipt.Id}/hard");
        }
    }

    [Fact]
    public async Task Managed_ThePublicBaseUrlIsDerivedFromTheRegisteredHost()
    {
        // Arrange
        CryptoService crypto = GetService<CryptoService>();
        await WithTenantContext(_a.TenantId, async db =>
        {
            await db.MailSettings.AddAsync(new MailSettingsEntity
            {
                SmtpServer = "127.0.0.1",
                Port = 25,
                Username = "test",
                Password = crypto.Encrypt("test"),
                FromMail = "noreply@test.de",
                EnableSsl = false
            });
            await db.SaveChangesAsync();
        });
        HttpClient client = ManagedClient("A.Example.Test:8443").WithBearerToken(TokenFor(_a));

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync("/enroll-form-settings",
            new EnrollFormSettingsRequest { SelfEnrollmentEnabled = true, LegalText = "<p>Text</p>" });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithTenantContext(_a.TenantId, async db =>
            (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl.ShouldBe($"https://{HostA}"));
        await WithTenantContext(_b.TenantId, async db =>
            (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl.ShouldBeNull());
    }

    [Fact]
    public async Task Managed_AnAdminLoginReplacesAnOutdatedStoredBaseUrl()
    {
        // Arrange
        await WithTenantContext(_a.TenantId, async db =>
        {
            (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl = "https://old.example.test";
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage response = await ManagedClient(HostA).PostAsJsonAsync("/auth/login",
            new LoginRequest { Username = "admin", Password = PasswordA });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ResolveBaseUrlAsync(_a.TenantId)).ShouldBe($"https://{HostA}");
        (await ResolveBaseUrlAsync(_b.TenantId)).ShouldBeNull();
    }

    [Fact]
    public async Task Managed_TheRateLimitCountsPerTenant()
    {
        // Arrange
        using WebApplicationFactory<Program> limited = _managed.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["RateLimiting:AuthLogin:PermitLimit"] = "2" })));
        HttpClient ClientFor(string host)
        {
            HttpClient client = limited.CreateClient();
            client.DefaultRequestHeaders.Host = host;
            return client;
        }

        LoginRequest wrong = new() { Username = "nobody", Password = "wrong" };

        // Act
        HttpStatusCode[] inA = new HttpStatusCode[3];
        for (int i = 0; i < 3; i++)
            inA[i] = (await ClientFor(HostA).PostAsJsonAsync("/auth/login", wrong)).StatusCode;
        HttpResponseMessage firstInB = await ClientFor(HostB).PostAsJsonAsync("/auth/login", wrong);

        // Assert
        inA[2].ShouldBe(HttpStatusCode.TooManyRequests);
        inA[0].ShouldNotBe(HttpStatusCode.TooManyRequests);
        firstInB.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Standalone_TheRateLimitStillCountsPerClientIp()
    {
        // Arrange
        using WebApplicationFactory<Program> limited = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["RateLimiting:AuthLogin:PermitLimit"] = "2" })));
        LoginRequest wrong = new() { Username = "nobody", Password = "wrong" };

        // Act
        List<HttpStatusCode> statuses = [];
        foreach (string host in new[] { "one.example.test", "two.example.test", "three.example.test" })
        {
            HttpClient client = limited.CreateClient();
            client.DefaultRequestHeaders.Host = host;
            statuses.Add((await client.PostAsJsonAsync("/auth/login", wrong)).StatusCode);
        }

        // Assert
        statuses[2].ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private static string Unfold(string ics)
    {
        return ics.Replace("\r\n ", string.Empty).Replace("\n ", string.Empty);
    }

    private async Task<string?> ResolveBaseUrlAsync(Guid tenantId)
    {
        using IServiceScope scope = _managed.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IPublicBaseUrlResolver>().ResolveAsync();
    }

    private async Task<string> CreateFeedWithEventAsync(TenantSeed tenant, string host, string? storedBaseUrl)
    {
        await WithTenantContext(tenant.TenantId, async db =>
        {
            if (storedBaseUrl != null)
                (await db.WebPageConfigs.SingleAsync()).PublicBaseUrl = storedBaseUrl;

            DateTimeOffset start = DateTimeOffset.UtcNow.AddDays(1);
            db.CalendarEvents.Add(new CalendarEventEntity
            {
                Title = "Training",
                StartAt = start,
                EndAt = start.AddHours(1),
                SeriesEndAt = start.AddHours(1),
                OwnerUserId = tenant.AdminId,
                Visibility = CalendarEventVisibility.CLUB
            });
            await db.SaveChangesAsync();
        });

        HttpResponseMessage created = await ManagedClient(host).WithBearerToken(TokenFor(tenant)).PostAsync("/calendar/feed/token", null);
        return (await created.Content.ReadFromJsonAsync<CalendarFeedTokenResult>())!.Path;
    }

    private HttpClient ManagedClient(string host)
    {
        HttpClient client = _managed.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Host = host;
        return client;
    }

    private string TokenFor(TenantSeed tenant)
    {
        return JwtTestHelper.CreateToken(GetService<IConfiguration>(), tenant.AdminId, "admin", UserRole.ADMIN, tenantId: tenant.TenantId);
    }

    private async Task<TenantSeed> CreateTenantAsync(string host, string pageName, string password)
    {
        Guid tenantId = Guid.NewGuid();
        Guid adminId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Tenants.Add(new TenantEntity { Id = tenantId, Name = pageName });
            await db.SaveChangesAsync();
        });
        _hosts.Add(host, tenantId);
        await WithTenantContext(tenantId, async db =>
        {
            db.Users.Add(new UserEntity
            {
                Id = adminId,
                Username = "admin",
                PasswordHash = CryptoService.HashPassword(password),
                SecurityStamp = JwtTestHelper.TestSecurityStamp,
                Role = UserRole.ADMIN
            });
            db.WebPageConfigs.Add(new WebPageConfigEntity { PageName = pageName, Logo = "" });
            await db.SaveChangesAsync();
        });
        return new TenantSeed(tenantId, adminId);
    }

    private static async Task<ReceiptResult> CreateReceiptWithFileAsync(HttpClient client)
    {
        using MultipartFormDataContent content = new()
        {
            { new StringContent("10.00"), "amount" },
            { new StringContent(DateTime.UtcNow.ToString("O")), "receiptDate" }
        };
        ByteArrayContent file = new(MinimalPdfBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        content.Add(file, "files", "receipt.pdf");

        HttpResponseMessage response = await client.PostAsync("/receipts", content);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        ReceiptResult? result = await response.Content.ReadFromJsonAsync<ReceiptResult>(
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
            {
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
            });
        result.ShouldNotBeNull();
        return result;
    }
}

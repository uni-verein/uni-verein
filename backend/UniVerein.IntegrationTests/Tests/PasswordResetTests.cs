using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Shouldly;
using UniVerein.Api;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Security;
using UniVerein.Api.Services;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class PasswordResetTests : IntegrationTestBase
{
    private const string Username = "anna";
    private const string Email = "anna@test.de";
    private const string OldPassword = "Old-Password-123!";
    private const string NewPassword = "New-Password-456!";
    private const string PublicBaseUrl = "https://club.test.invalid";

    private AccountMailInbox _inbox = null!;

    public PasswordResetTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _inbox = await AccountMailInbox.StartAsync();
    }

    public override async Task DisposeAsync()
    {
        await _inbox.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task SeedMailAndBaseUrlAsync(bool mail = true, string? baseUrl = PublicBaseUrl)
    {
        CryptoService crypto = GetService<CryptoService>();
        await WithDbContext(async db =>
        {
            if (mail)
                db.MailSettings.Add(new MailSettingsEntity
                {
                    SmtpServer = "127.0.0.1",
                    Port = _inbox.Port,
                    Username = "test",
                    Password = crypto.Encrypt("test"),
                    FromMail = "noreply@test.de",
                    EnableSsl = false
                });

            if (baseUrl != null)
                db.WebPageConfigs.Add(new WebPageConfigEntity { PageName = "Test Club", Logo = "", PublicBaseUrl = baseUrl });

            await db.SaveChangesAsync();
        });
    }

    private async Task<UserEntity> CreateUserAsync(string username = Username, string? email = Email, UserRole role = UserRole.USER)
    {
        UserAccountService accounts = GetService<UserAccountService>();
        (UserOperationResult result, UserEntity? user) = await accounts.CreateAsync(username, email, OldPassword, role);
        result.Succeeded.ShouldBeTrue(result.Message);
        return user!;
    }

    private async Task<(Guid UserId, string Token)> RequestResetLinkAsync(string identifier = Username)
    {
        HttpResponseMessage response = await CreateClient().PostAsJsonAsync("/auth/forgot-password",
            new ForgotPasswordRequest { Identifier = identifier });
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        IReadOnlyList<MimeMessage> mails = await _inbox.WaitForMailsAsync(_inbox.Messages.Count + 1);
        (Guid userId, string token, string link) = AccountMailInbox.ParseLink(mails[^1]);
        link.ShouldStartWith($"{PublicBaseUrl}/reset-password?user=");
        return (userId, token);
    }

    private Task<HttpResponseMessage> ResetAsync(Guid userId, string token, string password, HttpClient? client = null, string? ip = null)
    {
        HttpRequestMessage message = new(HttpMethod.Post, "/auth/reset-password")
        {
            Content = JsonContent.Create(new ResetPasswordRequest { UserId = userId, Token = token, Password = password })
        };
        if (ip != null)
            message.Headers.Add("X-Real-IP", ip);

        return (client ?? CreateClient()).SendAsync(message);
    }

    private Task<HttpResponseMessage> LoginAsync(string password, string ip = "203.0.113.7", string username = Username)
    {
        HttpRequestMessage message = new(HttpMethod.Post, "/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest { Username = username, Password = password })
        };
        message.Headers.Add("X-Real-IP", ip);
        return CreateClient().SendAsync(message);
    }

    [Fact]
    public async Task Status_WithoutMailSettings_IsNotAvailable()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync(mail: false);

        // Act
        PasswordResetStatusResult? status = await CreateClient().GetFromJsonAsync<PasswordResetStatusResult>("/auth/password-reset/status");

        // Assert
        status.ShouldNotBeNull();
        status.Available.ShouldBeFalse();
    }

    [Fact]
    public async Task Status_WithMailSettingsButWithoutPublicBaseUrl_IsNotAvailable()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync(baseUrl: null);

        // Act
        PasswordResetStatusResult? status = await CreateClient().GetFromJsonAsync<PasswordResetStatusResult>("/auth/password-reset/status");

        // Assert
        status.ShouldNotBeNull();
        status.Available.ShouldBeFalse();
    }

    [Fact]
    public async Task Status_WithMailSettingsAndPublicBaseUrl_IsAvailable()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();

        // Act
        PasswordResetStatusResult? status = await CreateClient().GetFromJsonAsync<PasswordResetStatusResult>("/auth/password-reset/status");

        // Assert
        status.ShouldNotBeNull();
        status.Available.ShouldBeTrue();
    }

    [Fact]
    public async Task ForgotPassword_WithoutMailSettings_AnswersNeutralAndSendsNothing()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync(mail: false);
        await CreateUserAsync();

        // Act
        HttpResponseMessage response = await CreateClient().PostAsJsonAsync("/auth/forgot-password",
            new ForgotPasswordRequest { Identifier = Username });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await _inbox.CountAfterGracePeriodAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task ForgotPassword_ByUserName_SendsMailWithLinkToThePublicBaseUrl()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity user = await CreateUserAsync();

        // Act
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Assert
        userId.ShouldBe(user.Id);
        token.ShouldNotBeNullOrWhiteSpace();
        _inbox.Messages.Single().To.Mailboxes.Single().Address.ShouldBe(Email);
    }

    [Fact]
    public async Task ForgotPassword_ByEmailAddress_SendsMail()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity user = await CreateUserAsync();

        // Act
        (Guid userId, _) = await RequestResetLinkAsync(Email);

        // Assert
        userId.ShouldBe(user.Id);
    }

    [Fact]
    public async Task ForgotPassword_SpoofedHostHeader_StillUsesTheConfiguredPublicBaseUrl()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Host = "evil.example";

        // Act
        await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });
        IReadOnlyList<MimeMessage> mails = await _inbox.WaitForMailsAsync(1);

        // Assert
        AccountMailInbox.ParseLink(mails.Single()).Link.ShouldStartWith(PublicBaseUrl);
    }

    [Fact]
    public async Task ForgotPassword_UnknownUser_AnswersLikeAKnownUser()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();

        // Act
        HttpResponseMessage known = await CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });
        HttpResponseMessage unknown = await CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = "nobody" });
        HttpResponseMessage unknownEmail = await CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = "nobody@test.de" });

        // Assert
        unknown.StatusCode.ShouldBe(known.StatusCode);
        unknownEmail.StatusCode.ShouldBe(known.StatusCode);
        (await unknown.Content.ReadAsStringAsync()).ShouldBe(await known.Content.ReadAsStringAsync());
        (await unknownEmail.Content.ReadAsStringAsync()).ShouldBe(await known.Content.ReadAsStringAsync());
        (await _inbox.WaitForMailsAsync(1)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ForgotPassword_KnownAndUnknownUser_TakeAtLeastTheMinimumResponseTime()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        using WebApplicationFactory<Startup> slow = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AccountTokenOptions.PasswordResetMinimumResponseKey] = "500"
            })));
        HttpClient client = slow.CreateClient();

        // Act
        Stopwatch known = Stopwatch.StartNew();
        await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });
        known.Stop();
        Stopwatch unknown = Stopwatch.StartNew();
        await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = "nobody" });
        unknown.Stop();

        // Assert
        known.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(450);
        unknown.ElapsedMilliseconds.ShouldBeGreaterThanOrEqualTo(450);
    }

    [Fact]
    public async Task ForgotPassword_UserWithoutEmailAddress_SendsNoMail()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync(email: null);

        // Act
        HttpResponseMessage response = await CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await _inbox.CountAfterGracePeriodAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task ForgotPassword_RepeatedRequests_SendOnlyOneMailWithinTheInterval()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        using WebApplicationFactory<Startup> limited = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AccountTokenOptions.PasswordResetMailIntervalKey] = "600"
            })));
        HttpClient client = limited.CreateClient();

        // Act
        for (int i = 0; i < 3; i++)
            (await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username }))
                .StatusCode.ShouldBe(HttpStatusCode.Accepted);

        // Assert
        (await _inbox.WaitForMailsAsync(1)).Count.ShouldBe(1);
        (await _inbox.CountAfterGracePeriodAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task ForgotPassword_OwnRateLimit_AnswersTooManyRequestsWithoutBlockingTheLogin()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        using WebApplicationFactory<Startup> limited = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:PasswordReset:PermitLimit"] = "2"
            })));
        HttpClient client = limited.CreateClient();

        // Act
        HttpStatusCode first = (await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = "x" })).StatusCode;
        HttpStatusCode second = (await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = "x" })).StatusCode;
        HttpStatusCode third = (await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = "x" })).StatusCode;
        HttpResponseMessage login = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = Username, Password = OldPassword });

        // Assert
        first.ShouldBe(HttpStatusCode.Accepted);
        second.ShouldBe(HttpStatusCode.Accepted);
        third.ShouldBe(HttpStatusCode.TooManyRequests);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ForgotPassword_UserWithOpenInvitation_SendsNoMail()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserAccountService accounts = GetService<UserAccountService>();
        (UserOperationResult created, UserEntity? invited, _) = await accounts.CreateInvitedAsync(Email, UserRole.USER, DateTimeOffset.UtcNow.AddDays(1));
        created.Succeeded.ShouldBeTrue();

        // Act
        HttpResponseMessage response = await CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = invited!.Username });

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await _inbox.CountAfterGracePeriodAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task ResetPassword_EndToEnd_SetsTheNewPasswordAndEndsAllSessions()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity user = await CreateUserAsync();
        (await LoginAsync(OldPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        string stampBefore = await GetStampAsync(user.Id);
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Act
        HttpResponseMessage reset = await ResetAsync(userId, token, NewPassword);

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetStampAsync(user.Id)).ShouldNotBe(stampBefore);
        (await LoginAsync(OldPassword)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_SessionIssuedBeforeTheReset_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity user = await CreateUserAsync(role: UserRole.ADMIN);
        string oldToken = JwtTestHelper.CreateToken(GetService<IConfiguration>(), user.Id, Username, UserRole.ADMIN,
            securityStamp: await GetStampAsync(user.Id));
        HttpClient session = CreateClient().WithBearerToken(oldToken);
        (await session.GetAsync("/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Act
        await ResetAsync(userId, token, NewPassword);

        // Assert
        (await session.GetAsync("/auth/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetPassword_UserWithTwoFactor_StillNeedsTheSecondFactor()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity user = await CreateUserAsync();
        await WithDbContext(async db =>
        {
            UserEntity stored = await db.Users.SingleAsync(u => u.Id == user.Id);
            stored.TotpEnabled = true;
            stored.TotpSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
            await db.SaveChangesAsync();
        });
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Act
        await ResetAsync(userId, token, NewPassword);
        HttpResponseMessage login = await LoginAsync(NewPassword);
        string body = await login.Content.ReadAsStringAsync();

        // Assert
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldContain("requiresTwoFactor");
        await WithDbContext(async db => (await db.Users.SingleAsync(u => u.Id == user.Id)).TotpEnabled.ShouldBeTrue());
    }

    [Fact]
    public async Task ResetPassword_SecondUseOfTheSameLink_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        (Guid userId, string token) = await RequestResetLinkAsync();
        (await ResetAsync(userId, token, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Act
        HttpResponseMessage second = await ResetAsync(userId, token, "Another-Password-789!");

        // Assert
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await LoginAsync(NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync("Another-Password-789!")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetPassword_AfterThePasswordWasChangedByOtherMeans_TheOpenLinkIsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity user = await CreateUserAsync();
        (Guid userId, string token) = await RequestResetLinkAsync();
        UserAccountService accounts = GetService<UserAccountService>();
        UserEntity stored = (await GetService<Microsoft.AspNetCore.Identity.UserManager<UserEntity>>().FindByIdAsync(user.Id.ToString()))!;
        (await accounts.UpdateAsync(stored, new UserChange(null, null, "Changed-Password-1!", null), Guid.NewGuid())).Succeeded.ShouldBeTrue();

        // Act
        HttpResponseMessage reset = await ResetAsync(userId, token, NewPassword);

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task ResetPassword_ExpiredLink_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        using WebApplicationFactory<Startup> shortLived = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AccountTokenOptions.PasswordResetLifetimeKey] = "0.02"
            })));
        HttpClient client = shortLived.CreateClient();
        await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });
        (Guid userId, string token, _) = AccountMailInbox.ParseLink((await _inbox.WaitForMailsAsync(1)).Single());

        // Act
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        HttpResponseMessage reset = await ResetAsync(userId, token, NewPassword, client);

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await LoginAsync(OldPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_TamperedToken_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Act
        HttpResponseMessage reset = await ResetAsync(userId, token[..^4] + "AAAA", NewPassword);

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task ResetPassword_UnknownUser_AnswersLikeAnInvalidToken()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        (_, string token) = await RequestResetLinkAsync();

        // Act
        HttpResponseMessage reset = await ResetAsync(Guid.NewGuid(), token, NewPassword);

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Theory]
    [InlineData("short1A!")]
    [InlineData("alllowercase-1234")]
    [InlineData("NoDigitsHere-abc")]
    public async Task ResetPassword_PasswordAgainstThePolicy_IsRejectedAndTheLinkStaysUsable(string weakPassword)
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Act
        HttpResponseMessage weak = await ResetAsync(userId, token, weakPassword);
        HttpResponseMessage strong = await ResetAsync(userId, token, NewPassword);

        // Assert
        weak.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        strong.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ResetPassword_PasswordLongerThan128Characters_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        (Guid userId, string token) = await RequestResetLinkAsync();

        // Act
        HttpResponseMessage reset = await ResetAsync(userId, token, "Aa1!" + new string('x', 130));

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ResetPassword_AfterTheLoginWasLocked_ClearsTheThrottleAndAllowsTheLogin()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        for (int i = 0; i < 3; i++)
            (await LoginAsync("Wrong-Password-1!")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(OldPassword)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Act
        (Guid userId, string token) = await RequestResetLinkAsync();
        HttpResponseMessage reset = await ResetAsync(userId, token, NewPassword, ip: "203.0.113.7");
        HttpResponseMessage login = await LoginAsync(NewPassword);

        // Assert
        reset.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_WhileTheLoginIsLockedOut_ForgotPasswordStillWorks()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        for (int i = 0; i < 3; i++)
            await LoginAsync("Wrong-Password-1!");

        // Act
        HttpResponseMessage forgot = await CreateClient().PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });

        // Assert
        forgot.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await _inbox.WaitForMailsAsync(1)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ResetPassword_WrongTokensDoNotCountAsLoginFailures()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await CreateUserAsync();
        for (int i = 0; i < 5; i++)
            (await ResetAsync(Guid.NewGuid(), "invalid", NewPassword)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Act
        HttpResponseMessage login = await LoginAsync(OldPassword);

        // Assert
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetToken_FromAnotherTenant_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        UserEntity userOfDefaultTenant = await CreateUserAsync();
        (Guid userId, string token) = await RequestResetLinkAsync();
        TestTenantHosts hosts = new();
        hosts.Add("a.example.test", TenantEntity.DefaultId);
        Guid otherTenantId = await CreateTenantAsync();
        hosts.Add("b.example.test", otherTenantId);
        Guid otherUserId = Guid.NewGuid();
        await WithTenantContext(otherTenantId, async db =>
        {
            db.Users.Add(new UserEntity
            {
                Id = otherUserId,
                Username = Username,
                PasswordHash = CryptoService.HashPassword(OldPassword),
                SecurityStamp = userOfDefaultTenant.SecurityStamp,
                Role = UserRole.USER
            });
            await db.SaveChangesAsync();
        });
        using WebApplicationFactory<Startup> managed = Factory.WithEdition(Edition.MANAGED, hosts);
        HttpClient other = managed.CreateClient();
        other.DefaultRequestHeaders.Host = "b.example.test";
        HttpClient own = managed.CreateClient();
        own.DefaultRequestHeaders.Host = "a.example.test";

        // Act
        HttpResponseMessage withUserOfTheTokenTenant = await ResetAsync(userId, token, NewPassword, other);
        HttpResponseMessage withUserOfTheOtherTenant = await ResetAsync(otherUserId, token, NewPassword, other);
        HttpResponseMessage inTheTokenTenant = await ResetAsync(userId, token, NewPassword, own);

        // Assert
        withUserOfTheTokenTenant.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        withUserOfTheOtherTenant.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        inTheTokenTenant.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ForgotPassword_InManaged_UsesTheResolvedHostForTheLink()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync(baseUrl: null);
        await CreateUserAsync();
        TestTenantHosts hosts = new();
        hosts.Add("club.example.test", TenantEntity.DefaultId);
        using WebApplicationFactory<Startup> managed = Factory.WithEdition(Edition.MANAGED, hosts);
        HttpClient client = managed.CreateClient();
        client.DefaultRequestHeaders.Host = "club.example.test";

        // Act
        await client.PostAsJsonAsync("/auth/forgot-password", new ForgotPasswordRequest { Identifier = Username });
        IReadOnlyList<MimeMessage> mails = await _inbox.WaitForMailsAsync(1);

        // Assert
        AccountMailInbox.ParseLink(mails.Single()).Link.ShouldStartWith("https://club.example.test/reset-password?user=");
    }

    [Fact]
    public async Task SavingTheMailSettings_CapturesThePublicBaseUrlOnce()
    {
        // Arrange
        await WithDbContext(async db =>
        {
            db.WebPageConfigs.Add(new WebPageConfigEntity { PageName = "Test Club", Logo = "" });
            await db.SaveChangesAsync();
        });
        HttpClient admin = CreateAdminClient();
        admin.DefaultRequestHeaders.Host = "club.example.test";

        // Act
        HttpResponseMessage saved = await admin.PutAsJsonAsync("/mail", new MailSettingsRequest
        {
            SmtpServer = "127.0.0.1",
            Port = _inbox.Port,
            ImapServer = "127.0.0.1",
            ImapPort = 993,
            Username = "test",
            Password = "test",
            FromMail = "noreply@test.de",
            EnableSsl = false
        });
        admin.DefaultRequestHeaders.Host = "other.example.test";
        await admin.PutAsJsonAsync("/mail", new MailSettingsRequest
        {
            SmtpServer = "127.0.0.1",
            Port = _inbox.Port,
            ImapServer = "127.0.0.1",
            ImapPort = 993,
            Username = "test",
            Password = "test",
            FromMail = "noreply@test.de",
            EnableSsl = false
        });

        // Assert
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db => (await db.WebPageConfigs.SingleAsync(c => c.DeletedAt == null)).PublicBaseUrl.ShouldBe("http://club.example.test"));
    }

    [Theory]
    [InlineData(UserRole.ADMIN, "http://club.example.test")]
    [InlineData(UserRole.USER, null)]
    public async Task Login_CapturesThePublicBaseUrlOnlyForAnAdministrator(UserRole role, string? expected)
    {
        // Arrange
        await WithDbContext(async db =>
        {
            db.WebPageConfigs.Add(new WebPageConfigEntity { PageName = "Test Club", Logo = "" });
            await db.SaveChangesAsync();
        });
        await CreateUserAsync(role: role);
        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Host = "club.example.test";

        // Act
        HttpResponseMessage login = await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = Username, Password = OldPassword });

        // Assert
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        await WithDbContext(async db => (await db.WebPageConfigs.SingleAsync(c => c.DeletedAt == null)).PublicBaseUrl.ShouldBe(expected));
    }

    [Fact]
    public async Task Login_KeepsAStoredPublicBaseUrl()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync(mail: false);
        await CreateUserAsync(role: UserRole.ADMIN);
        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Host = "other.example.test";

        // Act
        await client.PostAsJsonAsync("/auth/login", new LoginRequest { Username = Username, Password = OldPassword });

        // Assert
        await WithDbContext(async db => (await db.WebPageConfigs.SingleAsync(c => c.DeletedAt == null)).PublicBaseUrl.ShouldBe(PublicBaseUrl));
    }

    private async Task<string> GetStampAsync(Guid userId)
    {
        string stamp = string.Empty;
        await WithDbContext(async db => stamp = (await db.Users.SingleAsync(u => u.Id == userId)).SecurityStamp!);
        return stamp;
    }
}

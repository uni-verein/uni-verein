using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using UniVerein.Api;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models;
using UniVerein.Api.Models.Enums;
using UniVerein.Api.Services;
using UniVerein.Api.Services.Accounts;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

[Collection("NonParallelTests")]
public class FirstAdminInvitationTests : IntegrationTestBase
{
    private const string HostA = "a.example.test";
    private const string HostB = "b.example.test";
    private const string Password = "First-Admin-Password-1!";

    private Guid _tenantA;
    private Guid _tenantB;
    private CapturingMailSender _mails = null!;
    private WebApplicationFactory<Startup> _managed = null!;

    public FirstAdminInvitationTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _tenantA = await CreateTenantAsync();
        _tenantB = await CreateTenantAsync();
        TestTenantHosts hosts = new();
        hosts.Add(HostA, _tenantA);
        hosts.Add(HostB, _tenantB);
        _mails = new CapturingMailSender();
        _managed = Factory.WithEdition(Edition.MANAGED, hosts)
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISystemMailSender>();
                services.AddSingleton<ISystemMailSender>(_mails);
            }));
    }

    public override async Task DisposeAsync()
    {
        await _managed.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<FirstAdminInvitationResult> InviteAsync(Guid tenantId, string email = "chef@club.test",
        string baseUrl = "https://a.club.test")
    {
        using IServiceScope scope = _managed.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IFirstAdminInviter>().InviteAsync(email, baseUrl);
    }

    private HttpClient CreateHostClient(string host)
    {
        HttpClient client = _managed.CreateClient();
        client.DefaultRequestHeaders.Host = host;
        return client;
    }

    private (Guid UserId, string Token, string Link) ReadLink(int index)
    {
        (Recipient Recipient, EmailRequest Request) mail = _mails.Sent.ElementAt(index);
        Match match = Regex.Match(mail.Request.HtmlBody, "href=\"([^\"]+)\"");
        match.Success.ShouldBeTrue();
        string link = WebUtility.HtmlDecode(match.Groups[1].Value);
        System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(new Uri(link).Query);
        return (Guid.Parse(query["user"]!), query["token"]!, link);
    }

    private Task<HttpResponseMessage> AcceptAsync(HttpClient client, Guid userId, string token)
    {
        return client.PostAsJsonAsync("/auth/invitation/accept", new AcceptInvitationRequest { UserId = userId, Token = token, Username = "chef", Password = Password });
    }

    [Fact]
    public async Task Invite_CreatesAPendingAdministratorOnlyInTheTenantAndSendsTheMail()
    {
        // Act
        FirstAdminInvitationResult result = await InviteAsync(_tenantA);

        // Assert
        result.Status.ShouldBe(FirstAdminInvitationStatus.INVITED);
        result.MailSent.ShouldBeTrue();
        result.UserId.ShouldNotBeNull();
        result.ExpiresAt.ShouldNotBeNull();
        _mails.Sent.Count.ShouldBe(1);
        _mails.Sent.Single().Recipient.Email.ShouldBe("chef@club.test");
        ReadLink(0).Link.ShouldStartWith("https://a.club.test/accept-invitation?user=");
        await WithTenantContext(_tenantA, async db =>
        {
            UserEntity user = await db.Users.SingleAsync();
            user.Id.ShouldBe(result.UserId!.Value);
            user.Role.ShouldBe(UserRole.ADMIN);
            (await db.UserInvitations.CountAsync()).ShouldBe(1);
        });
        await WithTenantContext(_tenantB, async db =>
        {
            (await db.Users.CountAsync()).ShouldBe(0);
            (await db.UserInvitations.CountAsync()).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Invite_ForATenantThatAlreadyHasAUser_IsRefused()
    {
        // Arrange
        await InviteAsync(_tenantA);

        // Act
        FirstAdminInvitationResult second = await InviteAsync(_tenantA, "other@club.test");

        // Assert
        second.Status.ShouldBe(FirstAdminInvitationStatus.TENANT_ALREADY_HAS_USERS);
        _mails.Sent.Count.ShouldBe(1);
        await WithTenantContext(_tenantA, async db => (await db.Users.CountAsync()).ShouldBe(1));
    }

    [Fact]
    public async Task Invite_ForATenantWhoseOnlyUserWasDeleted_IsStillRefused()
    {
        // Arrange
        FirstAdminInvitationResult first = await InviteAsync(_tenantA);
        await WithTenantContext(_tenantA, async db =>
        {
            db.Users.Remove(await db.Users.SingleAsync(u => u.Id == first.UserId));
            await db.SaveChangesAsync();
        });

        // Act
        FirstAdminInvitationResult second = await InviteAsync(_tenantA, "other@club.test");

        // Assert
        second.Status.ShouldBe(FirstAdminInvitationStatus.TENANT_ALREADY_HAS_USERS);
    }

    [Fact]
    public async Task Invite_TheSecondTenantStaysInvitableWithTheSameUserName()
    {
        // Arrange
        await InviteAsync(_tenantA);

        // Act
        FirstAdminInvitationResult inB = await InviteAsync(_tenantB, baseUrl: "https://b.club.test");

        // Assert
        inB.Status.ShouldBe(FirstAdminInvitationStatus.INVITED);
        _mails.Sent.Count.ShouldBe(2);
        ReadLink(1).Link.ShouldStartWith("https://b.club.test/accept-invitation?user=");
        await WithTenantContext(_tenantA, async db => (await db.Users.CountAsync()).ShouldBe(1));
        await WithTenantContext(_tenantB, async db => (await db.Users.CountAsync()).ShouldBe(1));
    }

    [Theory]
    [InlineData("", "https://a.club.test")]
    [InlineData("not-an-address", "https://a.club.test")]
    [InlineData("chef@club.test", "")]
    [InlineData("chef@club.test", "ftp://a.club.test")]
    [InlineData("chef@club.test", "a.club.test")]
    public async Task Invite_WithInvalidInput_IsRefusedAndCreatesNothing(string email, string baseUrl)
    {
        // Act
        FirstAdminInvitationResult result = await InviteAsync(_tenantA, email, baseUrl);

        // Assert
        result.Status.ShouldBe(FirstAdminInvitationStatus.INVALID);
        _mails.Sent.ShouldBeEmpty();
        await WithTenantContext(_tenantA, async db => (await db.Users.CountAsync()).ShouldBe(0));
    }

    [Fact]
    public async Task Accept_TheInvitationOfTheFirstAdministrator_WorksOnTheHostOfTheTenantOnly()
    {
        // Arrange
        FirstAdminInvitationResult invited = await InviteAsync(_tenantA);
        await InviteAsync(_tenantB, baseUrl: "https://b.club.test");
        (Guid userId, string token, _) = ReadLink(0);

        // Act
        HttpResponseMessage onTheOtherHost = await AcceptAsync(CreateHostClient(HostB), userId, token);
        HttpResponseMessage onTheOwnHost = await AcceptAsync(CreateHostClient(HostA), userId, token);
        HttpResponseMessage secondUse = await AcceptAsync(CreateHostClient(HostA), userId, token);
        HttpResponseMessage login = await CreateHostClient(HostA).PostAsJsonAsync("/auth/login", new LoginRequest { Username = "chef", Password = Password });

        // Assert
        userId.ShouldBe(invited.UserId!.Value);
        onTheOtherHost.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        onTheOwnHost.StatusCode.ShouldBe(HttpStatusCode.OK);
        secondUse.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Accept_TheInvitationOfTheFirstAdministrator_RotatesTheSecurityStamp()
    {
        // Arrange
        await InviteAsync(_tenantA);
        (Guid userId, string token, _) = ReadLink(0);
        string before = string.Empty;
        await WithTenantContext(_tenantA, async db => before = (await db.Users.SingleAsync(u => u.Id == userId)).SecurityStamp!);

        // Act
        (await AcceptAsync(CreateHostClient(HostA), userId, token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Assert
        await WithTenantContext(_tenantA, async db => (await db.Users.SingleAsync(u => u.Id == userId)).SecurityStamp.ShouldNotBe(before));
    }

    [Fact]
    public async Task Setup_InManaged_IsNotMapped()
    {
        // Act
        HttpResponseMessage setup = await CreateHostClient(HostA).PostAsJsonAsync("/setup", new SetupRequest
        {
            Token = "any-token",
            Username = "chef",
            Email = "chef@club.test",
            Password = Password
        });

        // Assert
        MappedRoutes(_managed).ShouldNotContain(r => r.StartsWith("setup", StringComparison.OrdinalIgnoreCase));
        setup.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await WithTenantContext(_tenantA, async db => (await db.Users.CountAsync()).ShouldBe(0));
    }

    [Fact]
    public void Setup_InStandalone_StaysMapped()
    {
        MappedRoutes(Factory).ShouldContain(r => r.StartsWith("setup/status", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> MappedRoutes(WebApplicationFactory<Startup> factory)
    {
        return factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText ?? string.Empty)
            .ToList();
    }
}

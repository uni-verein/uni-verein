using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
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
public class UserInvitationTests : IntegrationTestBase
{
    private const string Username = "berta";
    private const string Email = "berta@test.de";
    private const string Password = "Invited-Password-1!";
    private const string PublicBaseUrl = "https://club.test.invalid";

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private AccountMailInbox _inbox = null!;

    public UserInvitationTests(UniVereinWebApplicationFactory factory) : base(factory)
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

    private async Task SeedMailAndBaseUrlAsync(bool mail = true)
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

            db.WebPageConfigs.Add(new WebPageConfigEntity { PageName = "Test Club", Logo = "", PublicBaseUrl = PublicBaseUrl });
            await db.SaveChangesAsync();
        });
    }

    private Task<HttpResponseMessage> InviteAsync(HttpClient client, string email = Email, UserRole role = UserRole.USER)
    {
        return client.PostAsJsonAsync("/users", new UserRequest { Email = email, Role = role, Invite = true });
    }

    private async Task<(UserResult User, Guid UserId, string Token)> InviteAndReadMailAsync(HttpClient? admin = null,
        string email = Email, UserRole role = UserRole.USER)
    {
        int mailsBefore = _inbox.Messages.Count;
        HttpResponseMessage response = await InviteAsync(admin ?? CreateAdminClient(), email, role);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        UserResult user = (await response.Content.ReadFromJsonAsync<UserResult>(Json))!;
        IReadOnlyList<MimeMessage> mails = await _inbox.WaitForMailsAsync(mailsBefore + 1);
        (Guid userId, string token, string link) = AccountMailInbox.ParseLink(mails[^1]);
        link.ShouldStartWith($"{PublicBaseUrl}/accept-invitation?user=");
        userId.ShouldBe(user.Id);
        return (user, userId, token);
    }

    private Task<HttpResponseMessage> AcceptAsync(Guid userId, string token, string password = Password, HttpClient? client = null,
        string username = Username)
    {
        return (client ?? CreateClient()).PostAsJsonAsync("/auth/invitation/accept",
            new AcceptInvitationRequest { UserId = userId, Token = token, Username = username, Password = password });
    }

    private Task<HttpResponseMessage> LoginAsync(string password, string username = Username)
    {
        return CreateClient().PostAsJsonAsync("/auth/login", new LoginRequest { Username = username, Password = password });
    }

    private async Task<UserEntity> LoadAsync(Guid id)
    {
        UserEntity? user = null;
        await WithDbContext(async db => user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id));
        return user!;
    }

    private async Task<string> GetStampAsync(Guid userId)
    {
        string stamp = string.Empty;
        await WithDbContext(async db => stamp = (await db.Users.SingleAsync(u => u.Id == userId)).SecurityStamp!);
        return stamp;
    }

    [Fact]
    public async Task Invite_WithoutMailSettings_IsRefused()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync(mail: false);

        // Act
        HttpResponseMessage response = await InviteAsync(CreateAdminClient());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        await WithDbContext(async db => (await db.Users.AnyAsync(u => u.Username.StartsWith(UserAccountService.PlaceholderUserNamePrefix))).ShouldBeFalse());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-address")]
    public async Task Invite_WithoutAValidEmailAddress_IsRefused(string email)
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();

        // Act
        HttpResponseMessage response = await InviteAsync(CreateAdminClient(), email: email);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(UserRole.USER)]
    [InlineData(UserRole.FINANCIAL_MANAGER)]
    public async Task Invite_ByANonAdmin_IsForbidden(UserRole role)
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();

        // Act
        HttpResponseMessage response = await InviteAsync(CreateClient(role));

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Invite_WithAnEmailAddressOfAnotherUser_IsAConflict()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await GetService<UserAccountService>().CreateAsync("existing", Email, "Valid-Password-1", UserRole.USER);

        // Act
        HttpResponseMessage response = await InviteAsync(CreateAdminClient());

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Invite_SendsTheMailAndListsThePendingInvitation()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();

        // Act
        (UserResult created, _, _) = await InviteAndReadMailAsync(admin);
        UserResults? list = await admin.GetFromJsonAsync<UserResults>("/users", Json);

        // Assert
        created.Invitation.ShouldNotBeNull();
        created.Invitation.Status.ShouldBe("PENDING");
        created.Invitation.MailSent.ShouldBeTrue();
        created.Role.ShouldBe(UserRole.USER);
        _inbox.Messages.Single().To.Mailboxes.Single().Address.ShouldBe(Email);
        list!.Items.Single(u => u.Id == created.Id).Invitation!.Status.ShouldBe("PENDING");
    }

    [Fact]
    public async Task Invite_WhenTheMailServerFails_KeepsTheInvitationAndReportsItAsNotSent()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await WithDbContext(async db =>
        {
            MailSettingsEntity settings = await db.MailSettings.SingleAsync(m => m.DeletedAt == null);
            settings.Port = FakeSmtpServer.GetClosedPort();
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage response = await InviteAsync(CreateAdminClient());
        UserResult? created = await response.Content.ReadFromJsonAsync<UserResult>(Json);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        created!.Invitation!.MailSent.ShouldBeFalse();
    }

    [Fact]
    public async Task Invite_TheSetPasswordModeStaysAvailable()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();

        // Act
        HttpResponseMessage response = await CreateAdminClient().PostAsJsonAsync("/users",
            new UserRequest { Username = Username, Email = Email, Password = Password, Role = UserRole.USER });
        UserResult? created = await response.Content.ReadFromJsonAsync<UserResult>(Json);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        created!.Invitation.ShouldBeNull();
        (await LoginAsync(Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _inbox.CountAfterGracePeriodAsync(500)).ShouldBe(0);
    }

    [Fact]
    public async Task PendingUser_CannotLogInWithoutAcceptingTheInvitation()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await InviteAndReadMailAsync();

        // Act
        HttpResponseMessage login = await LoginAsync(Password);

        // Assert
        login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Accept_EndToEnd_SetsThePasswordAndAStatusNewSecurityStamp()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (UserResult created, Guid userId, string token) = await InviteAndReadMailAsync(admin);
        string stampBefore = await GetStampAsync(userId);

        // Act
        HttpResponseMessage accepted = await AcceptAsync(userId, token);
        AcceptInvitationResult? result = await accepted.Content.ReadFromJsonAsync<AcceptInvitationResult>();
        UserResults? list = await admin.GetFromJsonAsync<UserResults>("/users", Json);

        // Assert
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        result!.Username.ShouldBe(Username);
        (await GetStampAsync(userId)).ShouldNotBe(stampBefore);
        (await LoginAsync(Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        list!.Items.Single(u => u.Id == created.Id).Invitation.ShouldBeNull();
    }

    [Fact]
    public async Task Invite_NeedsNoUsername_AndKeepsAPlaceholderUntilTheInvitationIsAccepted()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();

        // Act
        (UserResult created, _, _) = await InviteAndReadMailAsync(admin);
        string html = _inbox.Messages.Single().HtmlBody.ShouldNotBeNull();

        // Assert
        created.Username.ShouldStartWith(UserAccountService.PlaceholderUserNamePrefix);
        html.ShouldNotContain(created.Username);
        (await LoginAsync(Password, created.Username)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Accept_TheInvitedUserChoosesTheUsername_AndTheTrimmedNameReplacesThePlaceholder()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (UserResult created, Guid userId, string token) = await InviteAndReadMailAsync();

        // Act
        HttpResponseMessage accepted = await AcceptAsync(userId, token, username: "  frieda  ");

        // Assert
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await accepted.Content.ReadFromJsonAsync<AcceptInvitationResult>())!.Username.ShouldBe("frieda");
        (await LoginAsync(Password, "frieda")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(Password, created.Username)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Accept_WithAUsernameThatIsTaken_IsAConflictAndTheLinkStaysUsable()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        await GetService<UserAccountService>().CreateAsync("taken", "taken@test.de", "Valid-Password-1", UserRole.USER);
        (_, Guid userId, string token) = await InviteAndReadMailAsync();

        // Act
        HttpResponseMessage conflict = await AcceptAsync(userId, token, username: "taken");
        HttpResponseMessage retry = await AcceptAsync(userId, token, username: "free");

        // Assert
        conflict.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(Password, "free")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("this-user-name-is-definitely-much-longer-than-fifty-characters")]
    public async Task Accept_WithAnInvalidUsername_IsRejectedAndTheLinkStaysUsable(string username)
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, string token) = await InviteAndReadMailAsync();

        // Act
        HttpResponseMessage invalid = await AcceptAsync(userId, token, username: username);
        HttpResponseMessage valid = await AcceptAsync(userId, token);

        // Assert
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        valid.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Accept_SecondUseOfTheSameLink_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, string token) = await InviteAndReadMailAsync();
        (await AcceptAsync(userId, token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Act
        HttpResponseMessage second = await AcceptAsync(userId, token, "Another-Password-2!");

        // Assert
        second.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await LoginAsync(Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync("Another-Password-2!")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Accept_AfterTheInvitationExpired_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (UserResult created, Guid userId, string token) = await InviteAndReadMailAsync();
        DateTimeOffset original = Factory.FakeTime.GetUtcNow();
        try
        {
            Factory.FakeTime.SetUtcNow(created.Invitation!.ExpiresAt.AddMinutes(1));

            // Act
            HttpResponseMessage accepted = await AcceptAsync(userId, token);
            UserResults? list = await CreateAdminClient().GetFromJsonAsync<UserResults>("/users", Json);

            // Assert
            accepted.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            list!.Items.Single(u => u.Id == userId).Invitation!.Status.ShouldBe("EXPIRED");
        }
        finally
        {
            Factory.FakeTime.SetUtcNow(original);
        }
    }

    [Theory]
    [InlineData("short1A!")]
    [InlineData("alllowercase-1234")]
    public async Task Accept_PasswordAgainstThePolicy_IsRejectedAndTheLinkStaysUsable(string weakPassword)
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, string token) = await InviteAndReadMailAsync();

        // Act
        HttpResponseMessage weak = await AcceptAsync(userId, token, weakPassword);
        HttpResponseMessage strong = await AcceptAsync(userId, token);

        // Assert
        weak.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        strong.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Accept_TokenOfAPasswordReset_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, _) = await InviteAndReadMailAsync();
        Microsoft.AspNetCore.Identity.UserManager<UserEntity> users = GetService<Microsoft.AspNetCore.Identity.UserManager<UserEntity>>();
        UserEntity user = (await users.FindByIdAsync(userId.ToString()))!;
        string resetToken = await users.GeneratePasswordResetTokenAsync(user);

        // Act
        HttpResponseMessage accepted = await AcceptAsync(userId, resetToken);

        // Assert
        accepted.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Accept_TokenOfAnotherTenant_IsRejected()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, string token) = await InviteAndReadMailAsync();
        TestTenantHosts hosts = new();
        hosts.Add("a.example.test", TenantEntity.DefaultId);
        hosts.Add("b.example.test", await CreateTenantAsync());
        using WebApplicationFactory<Program> managed = Factory.WithEdition(Edition.MANAGED, hosts);
        HttpClient other = managed.CreateClient();
        other.DefaultRequestHeaders.Host = "b.example.test";
        HttpClient own = managed.CreateClient();
        own.DefaultRequestHeaders.Host = "a.example.test";

        // Act
        HttpResponseMessage inTheOtherTenant = await AcceptAsync(userId, token, client: other);
        HttpResponseMessage inTheOwnTenant = await AcceptAsync(userId, token, client: own);

        // Assert
        inTheOtherTenant.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        inTheOwnTenant.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Resend_SendsANewLinkAndTheOldLinkStopsWorking()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (_, Guid userId, string firstToken) = await InviteAndReadMailAsync(admin);

        // Act
        HttpResponseMessage resent = await admin.PostAsync($"/users/{userId}/invitation/resend", null);
        IReadOnlyList<MimeMessage> mails = await _inbox.WaitForMailsAsync(2);
        (_, string secondToken, _) = AccountMailInbox.ParseLink(mails[^1]);

        // Assert
        resent.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await resent.Content.ReadFromJsonAsync<UserResult>(Json))!.Invitation!.MailSent.ShouldBeTrue();
        (await AcceptAsync(userId, firstToken)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await AcceptAsync(userId, secondToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Resend_ForAUserWithoutOpenInvitation_IsNotFound()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (UserOperationResult _, UserEntity? user) = await GetService<UserAccountService>()
            .CreateAsync("regular", "regular@test.de", "Valid-Password-1", UserRole.USER);

        // Act
        HttpResponseMessage response = await CreateAdminClient().PostAsync($"/users/{user!.Id}/invitation/resend", null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Resend_ByANonAdmin_IsForbidden()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, _) = await InviteAndReadMailAsync();

        // Act
        HttpResponseMessage response = await CreateClient(UserRole.USER).PostAsync($"/users/{userId}/invitation/resend", null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Revoke_InvalidatesTheLinkAndRemovesThePendingUser()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (_, Guid userId, string token) = await InviteAndReadMailAsync(admin);

        // Act
        HttpResponseMessage revoked = await admin.DeleteAsync($"/users/{userId}/invitation");
        HttpResponseMessage again = await admin.DeleteAsync($"/users/{userId}/invitation");
        UserResults? list = await admin.GetFromJsonAsync<UserResults>("/users", Json);

        // Assert
        revoked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await AcceptAsync(userId, token)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        list!.Items.ShouldNotContain(u => u.Id == userId);
    }

    [Fact]
    public async Task Revoke_ForARegularUser_IsNotFoundAndKeepsTheUser()
    {
        // Arrange
        (UserOperationResult _, UserEntity? user) = await GetService<UserAccountService>()
            .CreateAsync("regular", "regular@test.de", "Valid-Password-1", UserRole.USER);

        // Act
        HttpResponseMessage response = await CreateAdminClient().DeleteAsync($"/users/{user!.Id}/invitation");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await WithDbContext(async db => (await db.Users.AnyAsync(u => u.Id == user.Id && u.DeletedAt == null)).ShouldBeTrue());
    }

    [Fact]
    public async Task DeleteUser_WithOpenInvitation_RemovesTheUserAndInvalidatesTheLink()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (_, Guid userId, string token) = await InviteAndReadMailAsync(admin);

        // Act
        HttpResponseMessage deleted = await admin.DeleteAsync($"/users/{userId}");

        // Assert
        deleted.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AcceptAsync(userId, token)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SettingAPasswordForAPendingUser_EndsTheInvitation()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (UserResult created, Guid userId, string token) = await InviteAndReadMailAsync(admin);

        // Act
        HttpResponseMessage patched = await admin.PatchAsJsonAsync($"/users/{userId}", new UserUpdateRequest { Password = "Admin-Set-Password-1!" });

        // Assert
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AcceptAsync(userId, token)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await LoginAsync("Admin-Set-Password-1!", created.Username)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await patched.Content.ReadFromJsonAsync<UserResult>(Json))!.Invitation.ShouldBeNull();
    }

    [Fact]
    public async Task ChangingTheEmailOfAPendingUser_InvalidatesTheSentLinkAndMarksItAsNotSent()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (_, Guid userId, string oldToken) = await InviteAndReadMailAsync(admin);

        // Act
        HttpResponseMessage patched = await admin.PatchAsJsonAsync($"/users/{userId}", new UserUpdateRequest { Email = "other@test.de" });
        UserResults? list = await admin.GetFromJsonAsync<UserResults>("/users", Json);
        UserResult result = list!.Items.Single(u => u.Id == userId);
        HttpResponseMessage resent = await admin.PostAsync($"/users/{userId}/invitation/resend", null);
        IReadOnlyList<MimeMessage> mails = await _inbox.WaitForMailsAsync(2);
        (_, string newToken, _) = AccountMailInbox.ParseLink(mails[^1]);

        // Assert
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        result.Invitation.ShouldNotBeNull();
        result.Invitation.MailSent.ShouldBeFalse();
        resent.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AcceptAsync(userId, oldToken)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await AcceptAsync(userId, newToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangingOnlyTheUsernameOfAPendingUser_KeepsTheSentLink()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (_, Guid userId, string token) = await InviteAndReadMailAsync(admin);

        // Act
        HttpResponseMessage patched = await admin.PatchAsJsonAsync($"/users/{userId}", new UserUpdateRequest { Username = "berta-renamed" });

        // Assert
        patched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AcceptAsync(userId, token)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LastAdminRule_AnOpenInvitationOfAnAdministratorDoesNotCountAsAnAdministrator()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        Guid actorId = EnsureActorUser(UserRole.ADMIN);
        HttpClient admin = CreateAdminClient();
        (_, Guid pendingAdminId, string token) = await InviteAndReadMailAsync(admin, role: UserRole.ADMIN);
        UserAccountService accounts = GetService<UserAccountService>();
        UserEntity actor = await LoadAsync(actorId);

        await WithDbContext(async db =>
        {
            db.Users.RemoveRange(await db.Users.Where(u => u.Role == UserRole.ADMIN && u.Id != actorId && u.Id != pendingAdminId).ToListAsync());
            await db.SaveChangesAsync();
        });
        // Act
        UserOperationResult whilePending = await accounts.DeleteAsync(actor, Guid.NewGuid());
        whilePending.Error.ShouldBe(UserOperationError.LAST_ADMIN, "delete");
        UserOperationResult demoteWhilePending = await accounts.UpdateAsync(actor, new UserChange(null, null, null, UserRole.USER), Guid.NewGuid());
        demoteWhilePending.Error.ShouldBe(UserOperationError.LAST_ADMIN, "demote");
        await AcceptAsync(pendingAdminId, token);
        UserEntity actorAgain = await LoadAsync(actorId);
        UserOperationResult afterAccept = await accounts.DeleteAsync(actorAgain, Guid.NewGuid());

        // Assert
        whilePending.Error.ShouldBe(UserOperationError.LAST_ADMIN);
        demoteWhilePending.Error.ShouldBe(UserOperationError.LAST_ADMIN);
        afterAccept.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public async Task LastAdminRule_ARevokedAdministratorInvitationCanBeRemovedAlthoughItIsTheOnlyOtherAdministrator()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        HttpClient admin = CreateAdminClient();
        (_, Guid pendingAdminId, _) = await InviteAndReadMailAsync(admin, role: UserRole.ADMIN);

        // Act
        HttpResponseMessage revoked = await admin.DeleteAsync($"/users/{pendingAdminId}/invitation");

        // Assert
        revoked.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Accept_InvitationOfAnAdministrator_GivesTheAdministratorRole()
    {
        // Arrange
        await SeedMailAndBaseUrlAsync();
        (_, Guid userId, string token) = await InviteAndReadMailAsync(role: UserRole.ADMIN);

        // Act
        await AcceptAsync(userId, token);

        // Assert
        await WithDbContext(async db => (await db.Users.SingleAsync(u => u.Id == userId)).Role.ShouldBe(UserRole.ADMIN));
    }

    [Fact]
    public async Task Accept_OwnRateLimit_AnswersTooManyRequests()
    {
        // Arrange
        using WebApplicationFactory<Program> limited = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:PasswordReset:PermitLimit"] = "2" })));
        HttpClient client = limited.CreateClient();

        // Act
        List<HttpStatusCode> codes = [];
        for (int i = 0; i < 3; i++)
            codes.Add((await AcceptAsync(Guid.NewGuid(), "invalid", client: client)).StatusCode);

        // Assert
        codes.ShouldBe([HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity, HttpStatusCode.TooManyRequests]);
    }
}

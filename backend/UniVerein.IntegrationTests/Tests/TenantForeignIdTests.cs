using System.Net;
using System.Text;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using UniVerein.Api.Tenancy;
using UniVerein.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantForeignIdTests : IntegrationTestBase
{
    public TenantForeignIdTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }

    private sealed class EndpointCase
    {
        public required string Method { get; init; }
        public required string Path { get; init; }
        public string Body { get; init; } = "{}";
        public override string ToString() => $"{Method} {Path}";
    }

    // The tokens in braces are replaced by the id of the matching record of the other tenant.
    private static readonly EndpointCase[] Cases =
    [
        new() { Method = "PUT", Path = "/calendar/categories/{calendarCategory}", Body = """{"name":"x","color":"#ffffff","isPublic":false}""" },
        new() { Method = "DELETE", Path = "/calendar/categories/{calendarCategory}" },
        new() { Method = "GET", Path = "/calendar/events/{event}" },
        new() { Method = "PUT", Path = "/calendar/events/{event}", Body = """{"title":"x","startAt":"2030-01-01T10:00:00Z","endAt":"2030-01-01T11:00:00Z","visibility":"CLUB"}""" },
        new() { Method = "DELETE", Path = "/calendar/events/{event}" },
        new() { Method = "POST", Path = "/calendar/events/{event}/exceptions", Body = """{"occurrenceStart":"2030-01-01T10:00:00Z"}""" },
        new() { Method = "PUT", Path = "/calendar/events/{event}/rsvp", Body = """{"status":"ACCEPTED"}""" },
        new() { Method = "POST", Path = "/calendar/events/{event}/subscription" },
        new() { Method = "DELETE", Path = "/calendar/events/{event}/subscription" },
        new() { Method = "PATCH", Path = "/contribution-plans/{plan}", Body = """{"name":"x"}""" },
        new() { Method = "DELETE", Path = "/contribution-plans/{plan}" },
        new() { Method = "POST", Path = "/contributions/{contribution}", Body = """{"paid":true}""" },
        new() { Method = "DELETE", Path = "/contributions/{contribution}" },
        new() { Method = "POST", Path = "/contributions/{contribution}/restore" },
        new() { Method = "DELETE", Path = "/creditor-config/{creditor}" },
        new() { Method = "DELETE", Path = "/web-page-config/{webPage}" },
        new() { Method = "PATCH", Path = "/link/{link}", Body = """{"link":"https://x.example","name":"x","icon":""}""" },
        new() { Method = "DELETE", Path = "/link/{link}" },
        new() { Method = "DELETE", Path = "/mail/{mail}" },
        new() { Method = "PUT", Path = "/member-categories/{memberCategory}", Body = """{"name":"x","category":"X"}""" },
        new() { Method = "DELETE", Path = "/member-categories/{memberCategory}" },
        new() { Method = "PUT", Path = "/income-categories/{incomeCategory}", Body = """{"name":"x"}""" },
        new() { Method = "DELETE", Path = "/income-categories/{incomeCategory}" },
        new() { Method = "PUT", Path = "/receipt-categories/{receiptCategory}", Body = """{"name":"x"}""" },
        new() { Method = "DELETE", Path = "/receipt-categories/{receiptCategory}" },
        new() { Method = "PATCH", Path = "/members/{member}", Body = """{"firstName":"x"}""" },
        new() { Method = "POST", Path = "/members/{member}" },
        new() { Method = "DELETE", Path = "/members/{member}" },
        new() { Method = "PATCH", Path = "/members/{ownMember}", Body = """{"contributionPlanId":"{plan}"}""" },
        new() { Method = "PATCH", Path = "/members/{ownMember}", Body = """{"memberCategoryId":"{memberCategory}"}""" },
        new() { Method = "GET", Path = "/receipts/{receipt}" },
        new() { Method = "GET", Path = "/receipts/{receipt}/files/{receipt}" },
        new() { Method = "PATCH", Path = "/receipts/{receipt}", Body = """{"vendor":"x"}""" },
        new() { Method = "POST", Path = "/receipts/{receipt}/pay", Body = """{"paid":true}""" },
        new() { Method = "POST", Path = "/receipts/{receipt}" },
        new() { Method = "DELETE", Path = "/receipts/{receipt}" },
        new() { Method = "DELETE", Path = "/receipts/{receipt}/hard" },
        new() { Method = "PUT", Path = "/income/{income}", Body = """{"payer":"x"}""" },
        new() { Method = "POST", Path = "/income/{income}", Body = """{"paid":true}""" },
        new() { Method = "DELETE", Path = "/income/{income}" },
        new() { Method = "POST", Path = "/income/{income}/restore" },
        new() { Method = "GET", Path = "/pending-self-enrollments/{pending}" },
        new() { Method = "PATCH", Path = "/pending-self-enrollments/{pending}", Body = """{"firstName":"x"}""" },
        new() { Method = "POST", Path = "/pending-self-enrollments/{pending}/approve" },
        new() { Method = "POST", Path = "/pending-self-enrollments/{pending}/reject", Body = """{"reason":"x"}""" },
        new() { Method = "PATCH", Path = "/users/{user}", Body = """{"username":"foreign-renamed"}""" },
        new() { Method = "DELETE", Path = "/users/{user}" },
        new() { Method = "DELETE", Path = "/users/{user}/2fa" },
        new() { Method = "GET", Path = "/sepa/export/{sepa}" }
    ];

    private async Task<Dictionary<string, Guid>> SeedForeignRecordsAsync(Guid otherTenant)
    {
        Dictionary<string, Guid> ids = [];
        Guid NewId(string key) => ids[key] = Guid.NewGuid();

        await WithTenantContext(otherTenant, async db =>
        {
            UserEntity user = new() { Id = NewId("user"), Username = "foreign-user", PasswordHash = "x", Role = UserRole.USER };
            MemberEntity member = new()
            {
                Id = NewId("member"),
                MandateId = "FOREIGN-1",
                FirstName = "Foreign",
                LastName = "Member",
                BirthdayEncrypted = "x",
                StreetEncrypted = "x",
                PostalCode = "12345",
                City = "Foreign"
            };
            db.Users.Add(user);
            db.Members.Add(member);
            db.MemberCategories.Add(new MemberCategoryEntity { Id = NewId("memberCategory"), Category = "FOREIGN", Name = "Foreign" });
            db.ContributionPlans.Add(new ContributionPlanEntity { Id = NewId("plan"), Name = "Foreign", Amount = 1 });
            db.ReceiptCategories.Add(new ReceiptCategoryEntity { Id = NewId("receiptCategory"), Name = "Foreign" });
            db.IncomeCategories.Add(new IncomeCategoryEntity { Id = NewId("incomeCategory"), Name = "Foreign" });
            db.CalendarCategories.Add(new CalendarCategoryEntity { Id = NewId("calendarCategory"), Name = "Foreign", Color = "#000000" });
            db.CalendarEvents.Add(new CalendarEventEntity
            {
                Id = NewId("event"),
                Title = "Foreign",
                OwnerUserId = user.Id,
                StartAt = DateTimeOffset.UtcNow.AddDays(1),
                EndAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(1)
            });
            db.Receipts.Add(new ReceiptEntity { Id = NewId("receipt"), UserId = user.Id, Amount = 1, ReceiptDate = DateTime.UtcNow });
            db.Incomes.Add(new IncomeEntity { Id = NewId("income"), Payer = "Foreign", Amount = 1 });
            db.Contributions.Add(new ContributionEntity { Id = NewId("contribution"), MemberEntity = member, Amount = 1, DueDate = DateTime.UtcNow });
            db.SepaExports.Add(new SepaExportEntity { Id = NewId("sepa"), Name = "Foreign", Amount = 1, Count = 1 });
            db.LinkSettings.Add(new LinkSettingsEntity { Id = NewId("link"), Name = "Foreign", Link = "https://foreign.example", Icon = "x" });
            db.CreditorConfigs.Add(new CreditorConfigEntity
            {
                Id = NewId("creditor"),
                Name = "Foreign",
                Iban_Encrypted = "x",
                Bic_Encrypted = "x",
                CreditorId = "DE00ZZZ00000000000",
                CityName = "Foreign",
                CountryCode = "DE"
            });
            db.WebPageConfigs.Add(new WebPageConfigEntity { Id = NewId("webPage") });
            db.MailSettings.Add(new MailSettingsEntity { Id = NewId("mail") });
            db.PendingSelfEnrollments.Add(new PendingSelfEnrollmentEntity
            {
                Id = NewId("pending"),
                ConfirmationTokenHash = "x",
                FirstName = "Foreign",
                LastName = "Pending",
                BirthdayEncrypted = "x",
                StreetEncrypted = "x",
                PostalCode = "12345",
                City = "Foreign",
                MotivationEncrypted = "x"
            });
            await db.SaveChangesAsync();
        });

        return ids;
    }

    private async Task WithTenantContext(Guid tenantId, Func<AppDbContext, Task> action)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static string Fill(string template, Dictionary<string, Guid> ids)
    {
        string result = template;
        foreach ((string key, Guid id) in ids)
            result = result.Replace("{" + key + "}", id.ToString());
        return result;
    }

    [Fact]
    public async Task ForeignIds_AreNotFoundOnEveryEndpointAndStayUntouched()
    {
        // Arrange
        Guid otherTenant = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Tenants.Add(new TenantEntity { Id = otherTenant, Name = "Other" });
            await db.SaveChangesAsync();
        });
        Dictionary<string, Guid> ids = await SeedForeignRecordsAsync(otherTenant);
        HttpClient admin = CreateAdminClient();

        // The member of the current tenant is only needed as the target of the id-in-body cases.
        Guid ownMemberId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Members.Add(new MemberEntity
            {
                Id = ownMemberId,
                MandateId = "OWN-1",
                FirstName = "Own",
                LastName = "Member",
                BirthdayEncrypted = "x",
                StreetEncrypted = "x",
                PostalCode = "12345",
                City = "Own"
            });
            await db.SaveChangesAsync();
        });
        Dictionary<string, Guid> idsWithOwn = new(ids) { ["ownMember"] = ownMemberId };

        // Act
        List<string> unexpected = [];
        foreach (EndpointCase endpoint in Cases)
        {
            using HttpRequestMessage request = new(new HttpMethod(endpoint.Method), Fill(endpoint.Path, idsWithOwn));
            if (endpoint.Method is "POST" or "PUT" or "PATCH")
                request.Content = new StringContent(Fill(endpoint.Body, idsWithOwn), Encoding.UTF8, "application/json");

            HttpResponseMessage response = await admin.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.NotFound)
                unexpected.Add($"{endpoint} => {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }

        // Assert
        unexpected.ShouldBeEmpty();
        await WithTenantContext(otherTenant, async db =>
        {
            (await db.MemberCategories.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.ContributionPlans.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.ReceiptCategories.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.IncomeCategories.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.CalendarCategories.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.CalendarEvents.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.Members.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.Receipts.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.Incomes.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.Contributions.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.LinkSettings.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.CreditorConfigs.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.WebPageConfigs.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.MailSettings.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.PendingSelfEnrollments.CountAsync(x => x.DeletedAt == null)).ShouldBe(1);
            (await db.Users.CountAsync(x => x.DeletedAt == null && x.Username == "foreign-user")).ShouldBe(1);
        });
    }

    [Fact]
    public async Task OwnIds_AreStillFoundOnTheSameEndpoints()
    {
        // Arrange
        HttpClient admin = CreateAdminClient();
        Guid planId = Guid.NewGuid();
        Guid categoryId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.ContributionPlans.Add(new ContributionPlanEntity { Id = planId, Name = "Own", Amount = 1 });
            db.MemberCategories.Add(new MemberCategoryEntity { Id = categoryId, Category = "OWN", Name = "Own" });
            await db.SaveChangesAsync();
        });

        // Act
        HttpResponseMessage plan = await admin.PatchAsync($"/contribution-plans/{planId}",
            new StringContent("""{"name":"Renamed"}""", Encoding.UTF8, "application/json"));
        HttpResponseMessage category = await admin.PutAsync($"/member-categories/{categoryId}",
            new StringContent("""{"name":"Renamed","category":"OWN"}""", Encoding.UTF8, "application/json"));

        // Assert
        plan.StatusCode.ShouldBe(HttpStatusCode.OK);
        category.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

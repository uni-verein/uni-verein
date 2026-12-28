using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;

namespace UniVerein.IntegrationTests.Infrastructure;

internal static class ForeignIdCases
{
    // The tokens in braces are replaced by the id of the matching record of the other tenant.
    public static readonly EndpointCase[] All =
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
        new() { Method = "GET", Path = "/sepa/export/{sepa}" },
        new() { Method = "DELETE", Path = "/notifications/{notification}" },
        new() { Method = "POST", Path = "/notifications/{notification}/read" },
        new() { Method = "DELETE", Path = "/users/{user}/invitation" },
        new() { Method = "POST", Path = "/users/{user}/invitation/resend" },
        new() { Method = "POST", Path = "/acknowledgements", Body = """{"source":"MANUAL","id":"{income}"}""" },
        new() { Method = "POST", Path = "/acknowledgements", Body = """{"source":"CONTRIBUTION","id":"{contribution}"}""" },
        new() { Method = "POST", Path = "/income", RejectedAsInvalid = true, Body = """{"categoryId":"{incomeCategory}","payer":"x","amount":1,"incomeDate":"2030-01-01T00:00:00Z"}""" },
        new() { Method = "POST", Path = "/members", RejectedAsInvalid = true, Body = """{"gender":"MALE","firstName":"x","lastName":"x","birthday":"2000-01-01T00:00:00Z","street":"x","postalCode":"24103","city":"x","countryCode":"DE","email":"foreign-check@test.de","bulkMail":"ALLOWED","startOfStudies":"2020-01-01T00:00:00Z","iban":"DE89370400440532013000","bic":"DEUTDEDEXXX","sepaConsent":"2020-01-01T00:00:00Z","memberCategoryId":"{memberCategory}"}""" },
        new() { Method = "POST", Path = "/calendar/events", RejectedAsInvalid = true, Body = """{"title":"x","startAt":"2030-01-01T10:00:00Z","endAt":"2030-01-01T11:00:00Z","visibility":"CLUB","categoryId":"{calendarCategory}"}""" }
    ];

    public static async Task<Dictionary<string, Guid>> SeedAsync(Func<Guid, Func<AppDbContext, Task>, Task> withTenant, Guid otherTenant)
    {
        Dictionary<string, Guid> ids = [];
        Guid NewId(string key) => ids[key] = Guid.NewGuid();

        await withTenant(otherTenant, async db =>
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
                Visibility = CalendarEventVisibility.CLUB,
                StartAt = DateTimeOffset.UtcNow.AddDays(1),
                EndAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
                SeriesEndAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(1)
            });
            db.Notifications.Add(new NotificationEntity { Id = NewId("notification"), UserId = user.Id, Type = NotificationType.CALENDAR_INVITATION });
            db.Receipts.Add(new ReceiptEntity { Id = NewId("receipt"), UserId = user.Id, Amount = 1, ReceiptDate = DateTime.UtcNow });
            db.Incomes.Add(new IncomeEntity
            {
                Id = NewId("income"),
                CategoryId = ids["incomeCategory"],
                Payer = "Foreign",
                Amount = 1,
                IncomeDate = DateTime.UtcNow,
                Paid = DateTimeOffset.UtcNow,
                PaymentDate = DateTime.UtcNow
            });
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

    public static string Fill(string template, Dictionary<string, Guid> ids)
    {
        string result = template;
        foreach ((string key, Guid id) in ids)
            result = result.Replace("{" + key + "}", id.ToString());
        return result;
    }
}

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
        Dictionary<string, Guid> ids = await ForeignIdCases.SeedAsync(WithTenantContext, otherTenant);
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
        foreach (EndpointCase endpoint in ForeignIdCases.All)
        {
            using HttpRequestMessage request = new(new HttpMethod(endpoint.Method), ForeignIdCases.Fill(endpoint.Path, idsWithOwn));
            if (endpoint.Method is "POST" or "PUT" or "PATCH")
                request.Content = new StringContent(ForeignIdCases.Fill(endpoint.Body, idsWithOwn), Encoding.UTF8, "application/json");

            HttpResponseMessage response = await admin.SendAsync(request);
            if (!endpoint.Accepts(response.StatusCode))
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

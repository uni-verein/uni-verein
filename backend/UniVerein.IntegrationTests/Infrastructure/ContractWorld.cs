using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Entities;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class ContractWorld
{
    public const string OwnMarker = "OwnMarker";

    private ContractWorld(TenantContractHost host, ContractTenant own, ContractTenant other, Dictionary<string, Guid> otherIds, Dictionary<string, Guid> ownIds)
    {
        Host = host;
        Own = own;
        Other = other;
        OtherIds = otherIds;
        OwnIds = ownIds;
    }

    public TenantContractHost Host { get; }
    public ContractTenant Own { get; }
    public ContractTenant Other { get; }
    public Dictionary<string, Guid> OtherIds { get; }
    public Dictionary<string, Guid> OwnIds { get; }

    public IEnumerable<string> OtherMarkers => OtherIds.Values.Select(id => id.ToString())
        .Concat(["foreign-user", "FOREIGN-1", "Foreign", "foreign.example"]);

    public static async Task<ContractWorld> CreateAsync(TenantContractHost host)
    {
        ContractTenant own = await host.CreateTenantAsync("Own");
        ContractTenant other = await host.CreateTenantAsync("Other");
        Dictionary<string, Guid> otherIds = await ForeignIdCases.SeedAsync(host.WithTenantContext, other.TenantId);
        Dictionary<string, Guid> ownIds = new()
        {
            ["ownMember"] = Guid.NewGuid(),
            ["memberCategory"] = Guid.NewGuid(),
            ["incomeCategory"] = Guid.NewGuid(),
            ["calendarCategory"] = Guid.NewGuid()
        };
        await host.WithTenantContext(own.TenantId, async db =>
        {
            db.MemberCategories.Add(new MemberCategoryEntity { Id = ownIds["memberCategory"], Category = "OWNCAT", Name = "Own" });
            db.IncomeCategories.Add(new IncomeCategoryEntity { Id = ownIds["incomeCategory"], Name = "Own" });
            db.CalendarCategories.Add(new CalendarCategoryEntity { Id = ownIds["calendarCategory"], Name = "Own", Color = "#000000" });
            db.Members.Add(new MemberEntity
            {
                Id = ownIds["ownMember"],
                MandateId = "OWN-1",
                FirstName = "Own",
                LastName = OwnMarker,
                BirthdayEncrypted = string.Empty,
                StreetEncrypted = string.Empty,
                PostalCode = "12345",
                City = "Own"
            });
            await db.SaveChangesAsync();
        });
        return new ContractWorld(host, own, other, otherIds, ownIds);
    }

    public async Task AddAuditLogAsync(ContractTenant tenant, string marker)
    {
        await Host.WithTenantContext(tenant.TenantId, async db =>
        {
            UserEntity admin = await db.Users.SingleAsync(x => x.Id == tenant.AdminId);
            db.AuditLogs.Add(new AuditLogEntity { User = admin, Action = "CONTRACT", Entity = marker, Data = marker });
            await db.SaveChangesAsync();
        });
    }
}

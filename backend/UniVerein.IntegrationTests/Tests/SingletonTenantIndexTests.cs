using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api.Tenancy;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class SingletonTenantIndexTests : IntegrationTestBase
{
    public SingletonTenantIndexTests(UniVereinWebApplicationFactory factory)
        : base(factory)
    {
    }

    public static TheoryData<string> SingletonTables =>
    [
        nameof(CreditorConfigEntity),
        nameof(WebPageConfigEntity),
        nameof(MailSettingsEntity),
        nameof(CalendarSettingsEntity)
    ];

    private static void AddRow(AppDbContext db, string entity, bool deleted)
    {
        DateTimeOffset? deletedAt = deleted ? DateTimeOffset.UtcNow : null;
        switch (entity)
        {
            case nameof(CreditorConfigEntity):
                db.CreditorConfigs.Add(new CreditorConfigEntity
                {
                    Name = "Testverein e.V.",
                    Iban_Encrypted = "x",
                    Bic_Encrypted = "x",
                    CreditorId = "DE98ZZZ09999999999",
                    CityName = "Kiel",
                    CountryCode = "DE",
                    DeletedAt = deletedAt
                });
                break;
            case nameof(WebPageConfigEntity):
                db.WebPageConfigs.Add(new WebPageConfigEntity { DeletedAt = deletedAt });
                break;
            case nameof(MailSettingsEntity):
                db.MailSettings.Add(new MailSettingsEntity { DeletedAt = deletedAt });
                break;
            case nameof(CalendarSettingsEntity):
                db.CalendarSettings.Add(new CalendarSettingsEntity { DeletedAt = deletedAt });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(entity), entity, null);
        }
    }

    private async Task AddRowAsync(Guid tenantId, string entity, bool deleted = false)
    {
        using IServiceScope scope = Factory.Services.GetRequiredService<IServiceScopeFactory>().CreateTenantScope(tenantId);
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        AddRow(db, entity, deleted);
        await db.SaveChangesAsync();
    }

    private async Task<Guid> CreateTenantAsync()
    {
        Guid tenantId = Guid.NewGuid();
        await WithDbContext(async db =>
        {
            db.Tenants.Add(new TenantEntity { Id = tenantId, Name = $"Tenant {tenantId}" });
            await db.SaveChangesAsync();
        });

        return tenantId;
    }

    [Theory]
    [MemberData(nameof(SingletonTables))]
    public async Task SecondActiveRowOfTheSameTenant_IsRejectedByTheDatabase(string entity)
    {
        // Arrange
        await AddRowAsync(TenantEntity.DefaultId, entity);

        // Act & Assert
        await Should.ThrowAsync<DbUpdateException>(() => AddRowAsync(TenantEntity.DefaultId, entity));
    }

    [Theory]
    [MemberData(nameof(SingletonTables))]
    public async Task RowOfAnotherTenant_IsAccepted(string entity)
    {
        // Arrange
        Guid otherTenant = await CreateTenantAsync();
        await AddRowAsync(TenantEntity.DefaultId, entity);

        // Act & Assert
        await Should.NotThrowAsync(() => AddRowAsync(otherTenant, entity));
    }

    [Theory]
    [MemberData(nameof(SingletonTables))]
    public async Task SoftDeletedRows_DoNotBlockTheActiveRow(string entity)
    {
        // Arrange
        await AddRowAsync(TenantEntity.DefaultId, entity, deleted: true);
        await AddRowAsync(TenantEntity.DefaultId, entity, deleted: true);

        // Act & Assert
        await Should.NotThrowAsync(() => AddRowAsync(TenantEntity.DefaultId, entity));
    }

    [Fact]
    public void LinkSettings_RemainsAListWithoutUniqueIndexPerTenant()
    {
        AppDbContext db = GetService<AppDbContext>();

        IEntityType entityType = db.Model.FindEntityType(typeof(LinkSettingsEntity))!;

        entityType.GetIndexes().Where(i => i.IsUnique).ShouldBeEmpty();
    }

    [Fact]
    public void EveryTenantScopedTable_HasAnIndexThatStartsWithTenantId()
    {
        AppDbContext db = GetService<AppDbContext>();

        List<string> withoutLeadingIndex = db.Model.GetEntityTypes()
            .Where(e => typeof(TenantScopedEntity).IsAssignableFrom(e.ClrType))
            .Where(e => e.GetIndexes().All(i => i.Properties[0].Name != nameof(TenantScopedEntity.TenantId)))
            .Select(e => e.ClrType.Name)
            .ToList();

        withoutLeadingIndex.ShouldBeEmpty();
    }
}

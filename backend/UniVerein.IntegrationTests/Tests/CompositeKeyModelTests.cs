using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class CompositeKeyModelTests
{
    private static readonly IModel Model = new AppDbContext(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost;Database=model-only").Options,
        TimeProvider.System).Model;

    [Theory]
    [InlineData(typeof(ContributionEntity), typeof(MemberEntity), "MemberId")]
    [InlineData(typeof(MemberEntity), typeof(MemberCategoryEntity), "MemberCategoryId")]
    [InlineData(typeof(ReceiptEntity), typeof(ReceiptCategoryEntity), "CategoryId")]
    [InlineData(typeof(IncomeEntity), typeof(IncomeCategoryEntity), "CategoryId")]
    public void TheMainRelations_AreBoundToTheTenantOfTheParent(Type child, Type parent, string parentIdProperty)
    {
        // Act
        IForeignKey foreignKey = Model.FindEntityType(child)!.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == parent);

        // Assert
        foreignKey.Properties.Select(p => p.Name).ShouldBe([nameof(ITenantEntity.TenantId), parentIdProperty]);
        foreignKey.PrincipalKey.Properties.Select(p => p.Name).ShouldBe([nameof(ITenantEntity.TenantId), nameof(BaseEntity.Id)]);
    }

    [Fact]
    public void EveryTenantTable_HasAnIndexThatStartsWithTheTenant()
    {
        // Arrange
        List<string> without = [];
        foreach (IEntityType entityType in Model.GetEntityTypes().Where(e => typeof(ITenantEntity).IsAssignableFrom(e.ClrType)))
        {
            bool leading = entityType.GetIndexes().Any(i => i.Properties[0].Name == nameof(ITenantEntity.TenantId)) ||
                           entityType.GetKeys().Any(k => k.Properties[0].Name == nameof(ITenantEntity.TenantId)) ||
                           entityType.GetForeignKeys().Any(f => f.Properties[0].Name == nameof(ITenantEntity.TenantId));
            if (!leading)
                without.Add(entityType.GetTableName()!);
        }

        // Assert
        without.ShouldBeEmpty();
    }
}

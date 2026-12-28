using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class TenantRlsScriptGeneratorTests
{
    private const string WriteEnvironmentVariable = "UV_WRITE_RLS_SCRIPT";

    private static readonly IModel Model = new AppDbContext(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost;Database=model-only").Options,
        TimeProvider.System).Model;

    [Fact]
    public void TheScript_IsTheCheckedInSnapshot()
    {
        // Arrange
        string generated = TenantRlsScriptGenerator.Generate(Model);
        string path = SnapshotPath();
        if (Environment.GetEnvironmentVariable(WriteEnvironmentVariable) == "1")
        {
            File.WriteAllText(path, generated);
            return;
        }

        // Assert
        Normalize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "TenantRlsScript.sql")))
            .ShouldBe(Normalize(generated));
    }

    [Fact]
    public void EveryTableOfTheModel_IsEitherATenantTableOrAGlobalTable()
    {
        // Arrange
        List<string> all = Model.GetEntityTypes().Select(e => e.GetTableName()).OfType<string>().Distinct().ToList();
        List<string> classified = TenantRlsScriptGenerator.TenantTables(Model)
            .Concat(TenantRlsScriptGenerator.GlobalTables(Model)).ToList();

        // Assert
        all.Except(classified).ShouldBeEmpty();
        TenantRlsScriptGenerator.TenantTables(Model).Intersect(TenantRlsScriptGenerator.GlobalTables(Model)).ShouldBeEmpty();
    }

    [Fact]
    public void EveryTenantTable_HasAMandatoryTenantColumn()
    {
        foreach (IEntityType entityType in Model.GetEntityTypes().Where(e => typeof(ITenantEntity).IsAssignableFrom(e.ClrType)))
        {
            IProperty? tenant = entityType.FindProperty(nameof(ITenantEntity.TenantId));
            tenant.ShouldNotBeNull(entityType.ClrType.Name);
            tenant.IsNullable.ShouldBeFalse(entityType.ClrType.Name);
            tenant.GetColumnName().ShouldBe("tenant_id", entityType.ClrType.Name);
        }
    }

    [Fact]
    public void TheScript_CanBeGeneratedForOtherRoleNames()
    {
        // Act
        string script = TenantRlsScriptGenerator.Generate(Model, new TenantRlsRoles("a_app", "a_migrator", "a_worker"));

        // Assert
        script.ShouldContain("TO \"a_app\" USING");
        script.ShouldContain("TO \"a_migrator\" USING (true)");
        script.ShouldNotContain("app_tenant");
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n");
    }

    private static string SnapshotPath([CallerFilePath] string testFile = "")
    {
        return Path.Combine(Path.GetDirectoryName(testFile)!, "..", "Resources", "TenantRlsScript.sql");
    }
}

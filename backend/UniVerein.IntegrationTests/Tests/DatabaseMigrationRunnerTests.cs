using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UniVerein.Api.Persistence;
using UniVerein.DAL.Data;
using UniVerein.IntegrationTests.Infrastructure;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class DatabaseMigrationRunnerTests : IntegrationTestBase
{
    public DatabaseMigrationRunnerTests(UniVereinWebApplicationFactory factory) : base(factory)
    {
    }

    [Fact]
    public async Task MigrateAsync_WithAutoMigrateOff_StopsWhenMigrationsArePending()
    {
        // Arrange
        DatabaseMigrationRunner runner = new(ScopedServices.GetRequiredService<DatabaseAdministration>(),
            Configuration(("Database:AutoMigrate", "false")));

        // Act
        InvalidOperationException error = await Should.ThrowAsync<InvalidOperationException>(() => runner.MigrateAsync());

        // Assert
        error.Message.ShouldContain("Database:AutoMigrate");
        error.Message.ShouldContain("IdentityReceiptMetadataAndFirmwareTenant");
    }

    [Fact]
    public void TheRunnerIsRegisteredAndAutoMigrateIsOnByDefault()
    {
        ScopedServices.GetRequiredService<IConfiguration>().GetValue(DatabaseMigrationRunner.AutoMigrateKey, true).ShouldBeTrue();
        DatabaseMigrationRunner.AutoMigrateKey.ShouldBe("Database:AutoMigrate");
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value))
            .Build();
    }
}

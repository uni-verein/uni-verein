using Microsoft.Extensions.Configuration;
using Shouldly;
using UniVerein.Api.Backup;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class BackupProviderTests
{
    [Fact]
    public void Settings_AreTakenFromTheConnectionString()
    {
        // Arrange
        IConfiguration configuration = Configuration(
            ("ConnectionStrings:Default", "Host=postgres.internal;Port=6543;Database=club;Username=club_user;Password=s3cret;"));

        // Act
        PostgresConnectionSettings settings = PostgresConnectionSettings.From(configuration);

        // Assert
        settings.ShouldBe(new PostgresConnectionSettings("postgres.internal", 6543, "club_user", "club", "s3cret"));
    }

    [Fact]
    public void Settings_OfTheStandardCompose_KeepTheHostDbAndNoPort()
    {
        // Arrange
        IConfiguration configuration = Configuration(
            ("ConnectionStrings:Default", "Host=db;Database=uv;Username=uv_user;Password=pw"),
            ("ConnectionStrings:Database", "uv"),
            ("ConnectionStrings:DbUser", "uv_user"),
            ("ConnectionStrings:DbPassword", "pw"));

        // Act
        PostgresConnectionSettings settings = PostgresConnectionSettings.From(configuration);

        // Assert
        settings.ShouldBe(new PostgresConnectionSettings("db", null, "uv_user", "uv", "pw"));
    }

    [Fact]
    public void Settings_FallBackToTheSeparateKeysAndTheHostDb()
    {
        // Arrange
        IConfiguration configuration = Configuration(
            ("ConnectionStrings:Database", "uv"),
            ("ConnectionStrings:DbUser", "uv_user"),
            ("ConnectionStrings:DbPassword", "pw"));

        // Act
        PostgresConnectionSettings settings = PostgresConnectionSettings.From(configuration);

        // Assert
        settings.ShouldBe(new PostgresConnectionSettings("db", null, "uv_user", "uv", "pw"));
    }

    [Fact]
    public void Settings_IgnoreASqliteConnectionString()
    {
        // Arrange
        IConfiguration configuration = Configuration(
            ("ConnectionStrings:Default", "Data Source=:memory:"),
            ("ConnectionStrings:Database", "uv"),
            ("ConnectionStrings:DbUser", "uv_user"));

        // Act
        PostgresConnectionSettings settings = PostgresConnectionSettings.From(configuration);

        // Assert
        settings.Host.ShouldBe("db");
        settings.User.ShouldBe("uv_user");
        settings.Database.ShouldBe("uv");
    }

    [Fact]
    public void Settings_UseTheFirstHostOfAList()
    {
        // Arrange
        IConfiguration configuration = Configuration(
            ("ConnectionStrings:Default", "Host=primary,secondary;Database=uv;Username=u;Password=p"));

        // Act
        PostgresConnectionSettings settings = PostgresConnectionSettings.From(configuration);

        // Assert
        settings.Host.ShouldBe("primary");
    }

    [Fact]
    public void DumpArguments_ForTheStandardCompose_AreTheOnesOfTheOldVersion()
    {
        // Arrange
        PostgresConnectionSettings settings = new("db", null, "uv_user", "uv", "pw");

        // Act
        IReadOnlyList<string> arguments = PgDumpBackupProvider.BuildDumpArguments(settings);

        // Assert
        string.Join(' ', arguments).ShouldBe("-h db -U uv_user --format=plain --no-owner --clean --if-exists uv");
    }

    [Fact]
    public void RestoreArguments_ForTheStandardCompose_AreTheOnesOfTheOldVersion()
    {
        // Arrange
        PostgresConnectionSettings settings = new("db", null, "uv_user", "uv", "pw");

        // Act
        IReadOnlyList<string> arguments = PgDumpBackupProvider.BuildRestoreArguments(settings);

        // Assert
        string.Join(' ', arguments).ShouldBe("-X -h db -U uv_user -d uv -v ON_ERROR_STOP=1");
    }

    [Fact]
    public void Arguments_ContainThePortOnlyWhenOneIsConfigured()
    {
        // Arrange
        PostgresConnectionSettings settings = new("db.example.org", 6543, "u", "d", null);

        // Assert
        string.Join(' ', PgDumpBackupProvider.BuildDumpArguments(settings)).ShouldStartWith("-h db.example.org -p 6543 -U u");
        string.Join(' ', PgDumpBackupProvider.BuildRestoreArguments(settings)).ShouldStartWith("-X -h db.example.org -p 6543 -U u");
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value))
            .Build();
    }
}

using UniVerein.Api.Persistence;

namespace UniVerein.IntegrationTests.Infrastructure;

public class NoOpMigrationRunner : ITenantMigrationRunner
{
    public Task MigrateAsync() => Task.CompletedTask;

    public Task MigrateAfterRestoreAsync() => Task.CompletedTask;
}

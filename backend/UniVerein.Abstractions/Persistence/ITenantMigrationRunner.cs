using System.Threading.Tasks;

namespace UniVerein.Api.Persistence;

public interface ITenantMigrationRunner
{
    Task MigrateAsync();

    Task MigrateAfterRestoreAsync();
}

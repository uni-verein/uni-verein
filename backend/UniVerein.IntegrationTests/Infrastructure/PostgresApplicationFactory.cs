using UniVerein.Api;
using UniVerein.Testing;

namespace UniVerein.IntegrationTests.Infrastructure;

internal class PostgresApplicationFactory : PostgresApplicationFactory<Program>
{
    public PostgresApplicationFactory(string connectionString, bool rowLevelSecurity = false)
        : base(connectionString, rowLevelSecurity)
    {
    }
}

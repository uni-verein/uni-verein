using UniVerein.Api;

namespace UniVerein.IntegrationTests.Tests;

public class TenantSchemaPostgresTests : TenantSchemaContractTests<Program>
{
    public TenantSchemaPostgresTests(RlsDatabaseFixture<Program> database)
        : base(database)
    {
    }
}

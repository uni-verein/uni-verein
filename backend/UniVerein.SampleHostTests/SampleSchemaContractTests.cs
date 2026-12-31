using UniVerein.Api;
using UniVerein.Testing;

namespace UniVerein.SampleHostTests;

public class SampleSchemaContractTests : TenantSchemaContractTests<Program>
{
    public SampleSchemaContractTests(RlsDatabaseFixture<Program> database)
        : base(database)
    {
    }
}

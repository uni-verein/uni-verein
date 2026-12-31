# UniVerein.Testing

Test support for a host that is built on the UniVerein core. A host inherits the contract tests and runs them
against its own `ITenantResolver`, `IFileStorage` and other replaced contracts.

## Contract tests

| Base class                                        | Runs against                  | Checks                                                                   |
| ------------------------------------------------- | ----------------------------- | ------------------------------------------------------------------------ |
| `TenantIsolationContractTests<TEntryPoint>`       | SQLite in memory              | No request of one tenant reads or changes data of another                |
| `TenantIsolationPostgresContractTests<TEntryPoint>` | PostgreSQL, Row Level Security | The same, plus the policies of every tenant table                        |
| `TenantSchemaContractTests<TEntryPoint>`          | PostgreSQL                    | Every tenant table has `tenant_id` NOT NULL, a leading index and a policy |

```csharp
public class ContractTests : TenantIsolationContractTests<Program>,
    IClassFixture<UniVereinWebApplicationFactory<Program>>
{
    public ContractTests(UniVereinWebApplicationFactory<Program> factory) : base(factory) { }

    protected override void ConfigureServices(IServiceCollection services) { /* replace contracts */ }

    protected override Task<string> ProvisionTenantAsync(IServiceProvider services, Guid tenantId, string name)
    {
        /* make your resolver know the tenant and return its host name */
    }
}
```

## Surface for a host

- `ConfigureServices` replaces registrations. The contract tests run the host as `MANAGED` edition.
- `ProvisionTenantAsync` is called for every tenant the tests create. The default works with `TestHostTenantResolver`.
- `ExemptListRoutes` names own list routes that are not tenant data.
- `CreateFactory` (PostgreSQL isolation tests) returns a derived `PostgresApplicationFactory<TEntryPoint>`.
- `TenantSchemaContractTests` and `RlsDatabaseFixture` check the schema of the core without starting the host, so they
  need no configuration from it.

`UniVerein.SampleHostTests` inherits all three base classes.

## Helpers

`TenantTestData` (tenants and users), `JwtTestHelper` (tokens), `FakeMailService`, `CapturingMailSender`,
`MutableFakeTimeProvider`. The factories bring their own test settings (`AddUniVereinTestSettings`).

The PostgreSQL tests are skipped unless `UV_TEST_POSTGRES` holds the connection string of a server whose user may
create databases and roles.

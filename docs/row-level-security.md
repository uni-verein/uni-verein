# Row Level Security (PostgreSQL)

The core keeps tenants apart with query filters and a write guard. For a host that serves many tenants from one
database it can add a second layer in the database itself: PostgreSQL Row Level Security (RLS). A query that
forgets the filter then still sees only the rows of the current tenant, and without a tenant it sees none.

A self-hosted installation (`STANDALONE`) needs none of this. The option is off by default and nothing changes.

## What the core does

- `Tenancy:RowLevelSecurity=true` makes every database connection of the application announce its tenant:
  `set_config('app.tenant_id', '<tenant id>', false)` when the connection is opened and an empty value when it is
  given back (`PostgresTenantConnectionInitializer`, called by `TenantConnectionInterceptor`). Npgsql also resets the
  session when it returns a connection to its pool, so a pooled connection never keeps a tenant.
- **Fail closed:** the policies compare `tenant_id` with `NULLIF(current_setting('app.tenant_id', true), '')::uuid`.
  A connection without the setting, or with an empty one, sees no row and can write none.
- Work without an HTTP request (background services, `ForEachTenantAsync`, `ITenantScopeFactory`) runs in a scope that
  carries its tenant, so it announces that tenant like a request does.
- Global tables (`Tenants`, `FirmwareVersions`, `DataProtectionKeys`) have no policy; the application role only
  gets table rights on them.
- The option needs PostgreSQL. With SQLite the start fails when the option is on.
- `DatabaseAdministration.GenerateRowLevelSecurityScript()` generates the script from the EF model, one policy
  per table of every `ITenantEntity`. `DatabaseAdministration.VerifyRowLevelSecurityAsync()` checks the database and
  reports every table without `ENABLE`, `FORCE` or policy, and a current role that is a superuser, has `BYPASSRLS` or
  owns a table. A membership counts too: the role must not be a member of the owner, of the migrator role or of a role
  with `BYPASSRLS`. With the option on, the application logs the result at start (`Row Level Security: ...`).

## Rollout for a host

1. Create the roles once per cluster:
   - `app_tenant`: login role of the application. Only data rights, no owner, no `BYPASSRLS`.
   - `app_migrator`: owner of the tables, runs the migrations and the script.
   - `platform_worker`: login role with `BYPASSRLS` for platform work across tenants (provisioning, removal,
     metering). Every use should be logged by the host.
2. Run the migrations as `app_migrator` (`Database:AutoMigrate=false` for the application role, which then only
   checks that the schema is current).
3. Apply the generated script as `app_migrator` **after every migration**. It is idempotent: it drops and creates
   its policies again and grants the data rights. The policies are not part of the core migrations because
   they would get in the way of the owner and a self-hosted installation does not need them.
4. Start the application with `ConnectionStrings:Default` of `app_tenant` and `Tenancy:RowLevelSecurity=true`.
   The host should refuse to start when `VerifyRowLevelSecurityAsync()` reports a problem.

The script file for the default role names is checked in as a snapshot test
(`backend/UniVerein.IntegrationTests/Resources/TenantRlsScript.sql`); other role names go through
`TenantRlsRoles`.

## Connection pooling

The tenant is set for the session of the connection. This is safe with the Npgsql pool and with PgBouncer in
**session** pooling mode. PgBouncer in **transaction** pooling mode is not supported: an autocommit statement may then
run on another server connection than the one that received the setting, and a connection could keep the setting of
another client. Use a direct connection or session pooling for the application role.

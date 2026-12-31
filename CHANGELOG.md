# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.15.0] UV-107, UV-108, UV-109, UV-110

### Changed

- UV-110: **Package `UniVerein.Testing`.** A host inherits the tenant isolation and schema contract tests and runs them against its own `ITenantResolver`, `IFileStorage` and other contracts. Factories for SQLite and PostgreSQL, test data and fakes moved there from `UniVerein.IntegrationTests`; `UniVerein.SampleHostTests` shows the use of all three contract test classes; the schema test and the Row Level Security fixture need no host configuration. The hub connection contract no longer fails depending on timing. No change to the application.
- UV-109: **Entry points for hosts.** A host builds the core with `AddUniVereinCore(configuration, options => …)`, `UseUniVereinCore()`, `InitializeUniVereinCoreAsync()` (migration, seeding and the Row Level Security check) and `MapUniVereinCore()`; the standalone host consists only of these calls. `UniVereinOptions` sets the edition in code (`Managed` still cannot come from the configuration), the receipt storage path, switched-off features and the two pipeline callbacks `BeforeAuthentication` (after the tenant resolution, before rate limiting and authentication) and `ConfigureAuthentication`. The middleware order is part of the contract.
- UV-109: Core registrations use `TryAdd`, so a host can replace an implementation before or after `AddUniVereinCore`. The class `Startup` is gone. No change in behavior, no schema or configuration change.
- UV-108: **The core is a library of its own.** Controllers, services, hosted services, validators and security moved from `UniVerein.Api` to `UniVerein.Core`, the contracts a host implements or calls to `UniVerein.Abstractions`. `UniVerein.Api` is only the standalone host. Namespaces are unchanged, the Docker image behaves as before and an existing installation updates without a step: there is no schema or configuration change, and the stored Data Protection keys stay readable because `UniVerein.Api` forwards the moved key decryptor type (open password reset and invitation links stay valid). This holds for the update only: a Data Protection key that 1.15.0 or later creates cannot be read by 1.14.0, so after going back to 1.14.0 the links made with such a key no longer work and have to be sent again.
- UV-109: The demo reset never runs in the edition `Managed`, even if `Demo__Enabled` is set, so a stray environment variable cannot delete the data of a hosted tenant.
- UV-109: The log messages for rejected tokens, failed or forbidden requests and exceeded rate limits start with `UniVereinAuthenticationExtensions:` or `UniVereinRateLimitingExtensions:` instead of `Startup:`. Adjust log filters that search for the old prefix.
- UV-107: **`ITenantProvider` is now `ITenantContext`.** A pure rename before the core is split into packages, because the name becomes a public contract. No change in behavior.
- UV-107: `ForEachTenantAsync` takes an optional degree of parallelism (default `1`, one tenant after the other as before). A tenant that fails no longer keeps the tenants after it from being processed: every tenant runs, then the error is reported (several errors as `AggregateException`). With one tenant nothing changes, there is no schema change and an existing installation needs no step.

## [1.14.0] UV-101, UV-102, UV-103, UV-104, UV-105, UV-106

### Security
- UV-106: **Isolation contract tests for every endpoint.** A contract runs on SQLite and on PostgreSQL with Row Level Security: two tenants in one database, every endpoint is either covered by a case (foreign ids in path and body must be answered with 404 or a rejection and leave the other tenant untouched, every list endpoint must show nothing of the other tenant, audit log, receipts and hub connections stay separated) or listed with a reason. A new endpoint without a case fails the build. Architecture tests (NetArchTest) forbid direct access to the `DbContext` from the API, static tenant state and tenant context outside scoped services. A deliberately bypassed query filter is caught by the contract and contained by Row Level Security.
- UV-105: **The main relations are bound to the tenant in the database.** `Contributions` to `Members`, `Members` to `MemberCategories`, `Receipts` to `ReceiptCategories` and `Incomes` to `IncomeCategories` now use composite foreign keys `(tenant_id, parent_id)` on a unique `(tenant_id, id)` of the parent. A child row that points to a parent row of another tenant is refused by PostgreSQL, even if the write guard is bypassed and also with Row Level Security (foreign key checks run without it). The migration `AddCompositeTenantForeignKeys` checks the existing data first: if a row points to a parent row of another tenant it stops without any change and names the table, the row and both tenants. A normal installation has no such row and updates without a manual step.
- UV-104: **Row Level Security for hosts with many tenants (optional).** `Tenancy:RowLevelSecurity=true` (default off, `STANDALONE` needs nothing) makes each PostgreSQL connection announce its tenant as `app.tenant_id` and reset it when it is given back. `DatabaseAdministration.GenerateRowLevelSecurityScript()` generates one policy per tenant table from the EF model (`ENABLE` and `FORCE ROW LEVEL SECURITY`, rights for the roles `app_tenant`, `app_migrator` and `platform_worker`). The policies are not part of the migrations. Without a tenant a query sees no rows. `VerifyRowLevelSecurityAsync()` reports tables without policy and roles that bypass the rules, and the application logs it at start. No schema change, an existing installation does not change. See `docs/row-level-security.md`.
- UV-103: **Booking numbers and acknowledgement numbers are assigned one after the other per tenant.** Before, many payments marked as paid at the same moment could make the number assignment fail with `500` (the next number was read as `MAX(sequence)+1` and only three attempts were made). Now the assignment takes a per-tenant PostgreSQL advisory lock inside a transaction, the same pattern as for member numbers. The numbers stay gap-free and unique, two tenants never wait for each other, there is no schema change and an existing installation needs no step. SQLite (tests) works without the lock. New tests with two tenants and up to 60 parallel payments run against PostgreSQL (`UV_TEST_POSTGRES`, set in the CI).
- UV-102: **Session tokens are bound to the tenant.** Every tenant signs its session tokens with its own key and the token audience is the tenant id. The key of the default tenant is still `Jwt:Key`, so nothing changes in `STANDALONE`. Every other tenant gets a key derived from `Jwt:Key` and its tenant id (`IKeyProvider.GetJwtSigningKey(tenantId)`). A token of one tenant is rejected by every other tenant at the signature and at the audience, no matter what the `tenant_id` claim says. The 2FA challenge is signed with the key of its tenant as well. **Existing sessions end with this update**: tokens issued by an older version carry the old audience and are rejected once, the next login issues a valid one, no other step is needed.
- UV-102: The session cookie `uv_auth` stays host-only (no `Domain`), so it never reaches another tenant host. A test per tenant host guards this.
- UV-102: Every link that points to the application is built by `IPublicBaseUrlResolver`: the invitation, password reset and enrollment confirmation links, the links in calendar reminders and new-device mails and the event links of the calendar feed. `MANAGED` uses the host of the resolved tenant, `STANDALONE` the stored `PublicBaseUrl`. No link is built from a request header or a value of another tenant. Calendar reminders are built without a request: they use the stored value, which `MANAGED` keeps up to date with the tenant host at every admin login. Links that were already sent stay valid.

### Changed
- UV-101: **Safety net for the multi-tenancy work, no change in behavior.** A checked-in role matrix lists every endpoint with its access per role and its rate-limit policy, and tests compare it with the declared endpoints and call them as anonymous, `USER`, `FINANCIAL_MANAGER` and `ADMIN`. A PostgreSQL backup roundtrip test (two tenants, restore into an empty database, every table and the receipt files compared) and a seeder test for two tenants are new. The CI installs the PostgreSQL 17 client for them. The mail tests run much faster.

## [1.13.0] UV-97, UV-98, UV-99, UV-100, UV-118, UV-120

### Added
- UV-99: **Forgot password by mail.** `GET /auth/password-reset/status` tells the login page whether the link "Passwort vergessen?" is shown: only when the tenant has working mail settings and a public base URL. `POST /auth/forgot-password` (body `identifier`: user name or e-mail address) always answers `202` with the same body, whether the account exists, has no e-mail address or the mail settings are missing, and takes at least 400 ms (`Security:PasswordReset:MinimumResponseMilliseconds`). The mail is queued and sent in the background. One account gets at most one mail every two minutes (`Security:PasswordReset:MailIntervalSeconds`). `POST /auth/reset-password` (`userId`, `token`, `password`) answers `204`, `400` for a password that breaks the policy (the link stays usable) or `422` with `ACCOUNT_LINK_INVALID` for every unusable link (wrong, expired, used, other tenant, unknown user). Both endpoints have their own rate limit, `RateLimiting:PasswordReset:PermitLimit` (default 10 per 15 minutes and IP). Users without an e-mail address keep the reset by an administrator.
- UV-99: The reset link is valid for 60 minutes (`Security:PasswordReset:LifetimeMinutes`), once, and only in the tenant that issued it. The token is bound to the security stamp, so the password change that uses it also ends all sessions. 2FA stays required at the next login. A reset also clears a running login lockout of the account and of the address it is made from. The password policy (12 to 128 characters, four classes) applies. New pages `/forgot-password` and `/reset-password`.
- UV-99: **The Data Protection key ring is persisted.** New global table `DataProtectionKeys` (`IGlobalEntity`, part of the database backup). The keys are encrypted with a key derived from `CRYPTO_KEY` (AES-GCM), so a database dump alone cannot verify or forge a token. Before, the keys lived in the container and every restart would have invalidated issued links. Tokens are bound to the tenant by a tenant-specific purpose.
- UV-99: The link in the mail is built from the public base URL: in `STANDALONE` the stored `PublicBaseUrl` of the web page settings (never the `Host` header of the request, so no host-header poisoning), in `MANAGED` the resolved tenant host. An empty `PublicBaseUrl` is filled from the current request when an administrator saves the mail settings or the web page settings and at the login of an administrator, so an existing installation with mail settings offers the reset after the first administrator login without a manual step (an installation without any web page settings gets it once those exist).
- UV-100: **User invitation by mail.** `POST /users` accepts `"invite": true` with an e-mail address and a role, but no user name and no password (creating a user with a password stays possible and unchanged). The user exists at once under a placeholder name `invited-<id>` and cannot log in. `GET /users` returns `invitation` (`status` `PENDING` or `EXPIRED`, `expiresAt`, `mailSent`) for such users. The link is valid for seven days (`Security:Invitation:LifetimeHours`), once, and only in its tenant. `POST /users/{id}/invitation/resend` sends a new link and invalidates the old one, `DELETE /users/{id}/invitation` revokes it and removes the pending user. `POST /auth/invitation/accept` (`userId`, `token`, `username`, `password`) lets the invited user choose the user name and the password and sets a new security stamp. A taken user name answers `409` and keeps the link usable. The user can switch on 2FA afterwards as usual. `POST /users` with `invite` answers `422` while mail settings or the public base URL are missing.
- UV-100: Pending administrators do not count as administrators for the last-admin rules of `UserAccountService`, and a pending invitee can be removed without a replacement. Setting a password by an administrator ends the invitation.
- UV-100: **First administrator of a tenant for the managed host.** `IFirstAdminInviter.InviteAsync(email, publicBaseUrl)` creates the first administrator of the current tenant as a pending invitation and sends the mail through `ISystemMailSender`. It refuses with `TENANT_ALREADY_HAS_USERS` when the tenant has or had any user (soft-deleted ones count) and with `INVALID` for bad input. In `MANAGED` the setup controller is not mapped (`[UnavailableInEdition]`), so `/setup` and `/setup/status` do not exist there. `STANDALONE` keeps the setup dialog with `SETUP_TOKEN` unchanged.
- UV-99, UV-100: New frontend pages `/forgot-password`, `/reset-password` and `/accept-invitation`, the login link "Passwort vergessen?" (only when available) and, in the user dialog, the switch "Per E-Mail einladen" (only e-mail and role are asked, the invited user chooses the user name on `/accept-invitation`) with status, resend and revoke in the user list.
- UV-98: **Contributions need a DCO sign-off.** Every commit of a pull request must carry a `Signed-off-by` line (`git commit -s`) whose e-mail matches the author or committer. The new workflow `.github/workflows/dco.yml` checks this on pull requests. It only reads the commit messages through the GitHub API, so it runs without the `ready-for-ci` label. Pull requests of maintainers and Dependabot are skipped. `CONTRIBUTING.md` has a new section "Sign your commits (DCO)", the PR template and the README mention it. There is no CLA.
- UV-98: New `TRADEMARK.md` (trademark policy for the name and logo "uni-verein", linked from `README.md` and `docs/open-core.md`). The license stays Apache-2.0.
- UV-97: New page `docs/open-core.md` (core software, private extension for managed operation, what stays in the core) and an "Open Core" section in `CONTRIBUTING.md` (core rules, contract change policy, conventions). `README.md` links the page.
- UV-120: **Colors per club.** Admins set the main color and the sidebar under Webseiteneinstellungen > Darstellung: six presets, a color picker with a hex field and a live preview (sidebar, buttons, field, chip, dark mode, login page). The colors apply to all users, including the login, setup and enrollment pages. "Standardfarben" restores the defaults. Deleting the web page settings also clears the stored colors.
- UV-120: The sidebar is light by default and follows the light or dark mode of every user. Admins can also tint it dark in the tone of the main color ("Zur Hauptfarbe", it follows the main color while it is changed in the settings) or pick a custom color. Only the resulting color is stored. In dark mode the app darkens it automatically in the same hue. Menu text, icons, hover, dividers and the active entry adapt to its brightness.
- UV-120: Saving is blocked when white text on the main color or the menu text on the sidebar would be hard to read (contrast below 4.5:1), in the UI and in the API.
- UV-120: New endpoint `PUT /web-page-config/appearance` (ADMIN only). `GET /web-page-config` also returns `primaryColor` and `sidebarColor` (`null` means the defaults). Colors must be `#rrggbb`, anything else is rejected with 400. The columns `primary_color` and `sidebar_color` are added to `web_page_config`.
- UV-118: The login page gets the floating language toggle that the setup and enrollment pages already have.

### Security
- UV-99, UV-100: Changing your own e-mail address now requires the current password, like changing the password (`PATCH /users/account` and `PATCH /users/{id}` for the own account). Since the password reset sends a link to this address, a stolen session could otherwise redirect it. Wrong attempts count towards the login lockout. Admins can still change the address of other users without it.
- UV-99, UV-100: Changing the e-mail address of a user with an open invitation ends the validity of the link that was sent to the old address. The invitation shows as not sent until an administrator sends it again.

### Changed
- UV-99, UV-100: **All enum values are UPPER_CASE now.** `Edition` (`STANDALONE`, `MANAGED`, `DEMO`), `Feature` (`BACKUP`, `VERSION_CHECK`), `FeatureState` (`AVAILABLE`, `DISABLED_IN_DEMO`, `UNAVAILABLE`), `LoginAttemptScope`, `UserOperationError`, `AccountTokenOutcome` and `FirstAdminInvitationStatus` follow the rule of `UserRole`. **Breaking for hosts that use the contracts:** the host application of the managed operation has to use the new member names. The configuration `Edition` still reads any spelling, so `Standalone` and `Demo` keep working. `GET /web-page-config` returns `capabilities` as `["BACKUP","VERSION_CHECK"]` (was `backup`, `versionCheck`), and `invitation.status` of `GET /users` is `PENDING` or `EXPIRED` (was `pending`, `expired`). The frontend has to be updated together with the backend.
- UV-99, UV-100: **Update from the previous version needs no manual step.** One additive migration, `AddPasswordResetAndUserInvitations`, creates the tables `DataProtectionKeys` and `UserInvitations`. Nothing existing is changed. The key ring is created at the first use. Older backups can still be restored. Without mail settings the installation behaves as before (no link on the login page, the new endpoints answer neutrally). `UserRequest.password` is optional now. It is still required unless `invite` is set.
- UV-118: **New menu design.** The sidebar has grouped entries (Verein, Finanzen, Links, Betrieb, System). The active entry is a pill with an accent icon. Groups without a visible entry are hidden, so the role filters, `showMail`, `showSepa` and the backup capability behave as before. The club name wraps to three lines, the collapse button keeps its round shape, and an uploaded logo sits on a light tile.
- UV-118: Settings are split into "Allgemein" and "Beiträge & Kategorien". Sub-entries have no icons. The menu labels come from the new keys `pages.dashboard.menu.*` and drop "… verwalten" / "… konfigurieren" where the group already says it. Page titles keep their texts. The e2e tests use the new menu labels.
- UV-118: **Demo login redesigned.** The yellow block with plain-text credentials is replaced by a short notice, three selectable role cards (Admin, Nutzer, Finanzverwalter, each with one line on what the role may do) and the login form. A click on a card fills in the credentials, the button then reads "Anmelden als <role>", and editing a field deselects the card. Admin is preselected. `DemoDialog` is replaced by the components in `src/components/demo`, the credentials moved from the translations to `demoRoles.ts`.
- UV-118, UV-120: **One main color for the whole frontend.** The theme moves to `src/theme/createAppTheme.ts` and derives its colors (`palette.brand`, `palette.sidebar`, hover, tint, dark mode) from the main color of the club, default blue `#2f55c4` (dark mode lightened). Login, setup and the public enrollment pages share `palette.brand.authBackground` instead of four copied gradients. The mobile bottom navigation uses the sidebar colors. The browser and PWA theme colors are white. The default calendar category color follows the brand.
- UV-120: The last colors are cached in the browser. With a cache the app renders at once, without one (first visit) it waits for the first config load for at most two seconds, so the page does not flash the default colors. A 404 from `GET /web-page-config` clears the cached colors.

## [1.12.0] UV-87, UV-88, UV-89, UV-90, UV-91, UV-92, UV-93, UV-94, UV-95

### Added
- UV-92: **Editions and capabilities.** `IEditionInfo` (`Standalone`, `Managed`, `Demo`), `IFeatureGate` and `Feature` (`Backup`, `VersionCheck`) decide what an installation offers. `Managed` can only be set in code by the hosting application. The configuration key `Edition` accepts only `Standalone` (default) and `Demo`, anything else stops the start. `Demo__Enabled=true` stays the demo switch. `Standalone` behaves exactly as before.
- UV-92: `[RequiresFeature]` gates backup and version check per edition. A controller whose feature is not offered (`Managed`: backup) is not mapped and answers `404`. In `Demo` the backup and two-factor endpoints still answer `403` with `DEMO_MODE_DISABLED`. `GET /web-page-config` additionally returns `capabilities` (for example `["backup","versionCheck"]`). The menu and the dashboard hide what is missing (also the CSV import, which lives on the backup page).
- UV-93: **Infrastructure behind interfaces, behavior unchanged for existing installations.** `IFileStorage` (`LocalFileStorage`, same flat layout as before), `IBackupProvider` (`PgDumpBackupProvider`, reads `ConnectionStrings:Default` and falls back to the old keys), `IKeyProvider` (`CRYPTO_KEY`, `HMAC_KEY`, `Jwt:Key`, formats unchanged), `ISystemMailSender` and `ITenantMigrationRunner`.
- UV-93: `Database:AutoMigrate` (default `true`). With `false` the start stops and lists the pending migrations. A restore always migrates.
- UV-93: `ReceiptFiles` gets the nullable columns `size_bytes`, `sha256`, `storage_kind`, `storage_key` and `uploaded_at`. New uploads fill them, `ReceiptFileMaintenanceService` fills existing files in the background (30 seconds after the start and after every restore) and logs missing files and orphans as warnings. Nothing is changed or deleted.
- UV-94: **Tenant resolution.** `ITenantResolver` runs before the rate limiter and the authentication. `Standalone` and `Demo` always use the default tenant and ignore the `Host` header, so calendar feeds, embed and enroll links, tokens and `PublicBaseUrl` keep working behind any host name. `Managed` needs a resolver from the host application (unknown host: `404`, the start stops if only the default resolver is registered). `/health` needs no tenant.
- UV-94: Contracts for the managed operation: `ITenantEnumerator`, `ITenantScopeFactory`, `ITenantConnectionInitializer` and `IRateLimitKeyProvider` (client IP as before, `Managed`: tenant and IP). `EmailProgressHub` and `MailService` only reach connections of their own tenant, log events carry `TenantId`, and in `Managed` the `PublicBaseUrl` comes from the resolved host. New optional key `Calendar:Mail:MaxJobsPerTenantPerHour` (default `0`, off).

### Security
- Password hashing: waiting longer than `Security__PasswordHashing__QueueTimeoutSeconds` (default 5, 1 to 60) for a hashing slot ends with `503` and `PASSWORD_HASHING_BUSY` and does not count as a failed login. Cost parameters read from a stored hash are capped at 256 MiB, 10 iterations and 4 lanes (was 1 GiB, 100, 16). A hash above them counts as a wrong password. Hashes written by this application are not affected.
- `POST /auth/login` answers `400` for a password longer than 128 characters before any hash is computed.

### Changed
- UV-91: **ASP.NET Core Identity in the core. Everybody has to log in once again after the update**, because the token now carries the security stamp (claim `security_stamp`) instead of `session_version` and the claim `tenant_id` is mandatory. Request and response formats of `/auth/*` and `/users` are unchanged. Installations update as usual, migration and user preparation run at the start, no manual step.
- UV-91: Passwords. `UniVereinPasswordHasher` reads the old and the new format (`$argon2id$...`, `password_hash` is now 255 characters). A hash is rewritten at the next login, which ends the other sessions of that user. At most four hashes run at the same time (`Security__PasswordHashing__MaxConcurrency`, 1 to 64). The seeded admin and the demo users start in the new format.
- Password policy: **new passwords need 12 to 128 characters with an uppercase letter, a lowercase letter, a digit and a special character** (was 10 to 128). It applies when a password is set (setup, `POST /users`, `PATCH /users`, `PATCH /users/account`). Existing passwords keep working. The frontend checks the same rules and allows 128 characters. The API answers `400` with `Password must be 12 to 128 characters long and contain an uppercase letter, a lowercase letter, a digit and a special character.`
- UV-91: Schema (additive): `Users` gets `normalized_user_name`, `normalized_email` (HMAC, the address stays encrypted), `security_stamp` and `concurrency_stamp`, plus the unique indexes `(tenant_id, normalized_user_name)` and `(tenant_id, normalized_email)` for active users. New table `UserClaims` (empty, prepared for permissions). `session_version` is unused and is removed later. Stamps and normalized names are written by the migration, normalized e-mail addresses by `UserIdentityBackfillService` at every start and after a restore, so older backups can still be restored.
- UV-91: **User names are no longer case sensitive.** If two active users of one tenant only differ in upper and lower case, the migration stops without changes and names tenant and users. Rename or delete all but one (`Users.username` or `Users.deleted_at`) and start again. `POST /users` and `PATCH /users` answer `409` for an e-mail address another user of the tenant already has.
- UV-91: Own `UserStore` (always the tenant-filtered set), `IUserClaimsPrincipalFactory`, TOTP with replay protection and recovery codes on `UserRecoveryCodes` (old codes keep working). Login, lockout, the 2FA challenge and the new-device mail work as before. Logout, password change and enabling, disabling or resetting 2FA change the security stamp and end the sessions. `UserAccountService` holds the user rules (last admin, own role, self delete).
- UV-91: **A rollback to the previous version needs the backup** that the update asks for, because users that logged in after the update have a hash in the new format.
- UV-91: ASP.NET Core, EF Core and the test packages are raised from 10.0.15 to 10.0.16 (Identity needs it, and 10.0.15 has CVE-2026-136581 and CVE-2026-133289).
- UV-95: **`FirmwareVersionNotification` is tenant-scoped.** The table pointed at tenant-scoped users but was global. It now derives from `TenantScopedEntity` and `FirmwareService` uses `TenantRepository`, so each tenant notifies its own admins. `FirmwareVersion` stays global. `FirmwareVersionNotifications` gets `tenant_id` (filled from the user, the default tenant as fallback), index and foreign key. No endpoint changes.
- UV-91, UV-93, UV-95: All schema changes above are one additive migration, `IdentityReceiptMetadataAndFirmwareTenant`. Nothing is deleted and existing data updates without a manual step.
- UV-87: Housekeeping, no change in behavior: duplicate `ContributionService` registration removed, `redme.md` is now `README.md`, `AcknowledgementService.FindAsync` is now `FindExistingAsync`.
- UV-87: Packages updated within their major version: HtmlSanitizer, MailKit, Serilog (`AspNetCore`, `Sinks.Console`), `System.IdentityModel.Tokens.Jwt`, the test packages, and in the frontend MUI X, Tiptap, i18next, Vite, ESLint, Prettier, typescript-eslint and Playwright (the Playwright image in the CI now uses `v1.66.0-noble`, which has to match the `@playwright/test` version). `Serilog.Sinks.File` 8 and `Microsoft.Extensions.TimeProvider.Testing` 11 are taken over. Held back on purpose: ASP.NET Core, EF Core, Npgsql and `@microsoft/signalr` stay at the .NET 10 line (the 11 packages need `net11.0`), CsvHelper 34 (attribute API removed, so the CSV import and export need a rewrite), FullCalendar 7 (plugin packages are merged into the core, so the calendar pages need a migration), TypeScript 7 (`typescript-eslint` does not run on it) and `@vitejs/plugin-react` 6.3.1 (peer conflict with Babel 8).
- UV-88, UV-89, UV-90: Preparation, no change in behavior. Decisions are recorded in the concept (chapter 9). `ITenantEntity` and `ITrackedEntity` replace the base classes as markers for the data access layer (`TenantScopedEntity` and `BaseEntity` stay and implement them). `UserLookupAcrossTenantsTests` secures the user lookup across tenants.

## [1.11.2] UV-79, UV-80, UV-81, UV-82, UV-83, UV-84

### Security
- UV-83: The demo reset (`Demo__Enabled=true`) only runs when exactly one tenant exists (soft-deleted ones count). Otherwise `DemoDataService.ResetAsync()` logs a warning, returns `false` and deletes nothing (rows and receipt files). Before, it would have wiped all tenants. At startup a refused reset falls back to regular seeding. The single-tenant demo is unchanged, no migration. Tests in `DemoDataServiceTests`.
- UV-80: All 38 `Find`/`FindAsync` calls replaced by `FirstOrDefaultAsync(x => x.Id == id)`, so lookups visibly go through the tenant and soft-delete filters. No cross-tenant access existed before. Endpoint behavior is unchanged. `BannedApiAnalyzers` (`backend/BannedSymbols.txt`) now fails the build (`RS0030`) for `Find`/`FindAsync`, `IgnoreQueryFilters()` without a filter name and raw SQL. The demo reset is the only exception. Test: `TenantForeignIdTests` (foreign ids return 404, record untouched).
- UV-79: Saving throws a `TenantViolationException` when a new row carries another tenant, a row changes its `tenant_id`, or a row of another tenant is modified or deleted. Rows without a tenant are stamped with the current one. The migration `MultiTenancyHardening` (covers UV-79, UV-81 and UV-82) removes remaining constant `DEFAULT`s from `tenant_id`. On regular installations it changes nothing.
- Raised the `package.json` overrides for `minimatch` (^11.0.10) and `glob` (^14.0.7) and refreshed `package-lock.json` to close the Dependabot and `npm audit` advisories.
- `HtmlSanitizer` 11.0.26 to 11.0.74. `SanitizeStyle` no longer leaves a `style` declaration unchecked when AngleSharp.Css cannot read it back (it removes the attribute or rewrites it from the checked declarations), so `AllowedCssProperties`, `DisallowCssPropertyValue` and the URL checks always apply. Removing many disallowed tags or comments from wide input is no longer quadratic.
- Pinned the transitive packages `Microsoft.Bcl.Cryptography` (10.0.2 to 10.0.16, CVE-2026-128145) and `System.Text.Json` (11.0.0 to 11.0.1, CVE-2026-136570) as direct references of `UniVerein.Api`, so the Trivy scan of the backend passes again. Both are .NET denial-of-service fixes.

### Changed
- UV-84: All data access of the API now goes through `TenantRepository` and `GlobalRepository` in `UniVerein.DAL.Data`. `TenantRepository` always applies an explicit `TenantId` predicate, which stays active even with `IgnoreQueryFilters()`. `GlobalRepository` is limited to `IGlobalEntity` (`Tenants`, `FirmwareVersions`, `FirmwareVersionNotifications`). `AppDbContext` is `internal` to the data access layer, so the API cannot bypass the repositories. Saving, change tracker, transactions, member registry lock and `Detach()` moved behind the repositories. `Migrate`, `EnsureCreated` and the demo wipe (including its raw SQL) into the new `DatabaseAdministration`. The seeders work on the repositories and `DefaultDataSeeder` is now asynchronous. The tenant filter and guard from UV-79 stay as a second layer. No change in endpoint behavior, no migration. Tests: `TenantRepositoryTests`, `DataAccessArchitectureTests`.
- UV-82: Partial unique index on `tenant_id` (`deleted_at IS NULL`) for `CreditorConfigs`, `web_page_config`, `MailSettings` and `CalendarSettings`, so a tenant cannot have two active settings rows. If duplicates exist, the migration `MultiTenancyHardening` aborts without changes and names table and tenant. **Remove such duplicates by hand (set `deleted_at` on all but one row) before updating.** Two concurrent first saves no longer end in a 500. The loser saves as an update. Tests: `SingletonTenantIndexTests`.
- UV-82: Composite indexes starting with `tenant_id` for `Members`, `Contributions`, `Receipts`, `Incomes`, `AuditLogs`, `Notifications` and `CalendarEvents`, replacing the former single-column and overlapping indexes. The indexes on `AuditLogs` and `Notifications` are built with `CREATE INDEX CONCURRENTLY`, so the update does not block reads or writes. Checked with `EXPLAIN` on PostgreSQL 17 with large data sets.
- UV-81: Removed the fixed GUIDs of the administrator, the default contribution plan and the five default member categories from `Program.cs`. Categories are found by key (`ALL`, `STUDENT`), the plan by the new column `ContributionPlans.is_default` (unique per tenant), the administrator by user name and role. Seeding is split: `DefaultDataSeeder` creates the default tenant (and demo admin), the new `IReferenceDataSeeder` creates categories and plan per tenant. Existing ids are kept. The migration adds the column and marks the former default plan, no action needed.
- Dependency update (Dependabot). Backend: ASP.NET Core, EF Core, `Microsoft.Extensions.Caching.Memory` and `System.Security.Cryptography.Pkcs` 10.0.15, `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, `Microsoft.Extensions.TimeProvider.Testing` 10.11.1. Frontend: MUI 9.6, TipTap 3.35.1, i18next 27.2.10, Vite 8.4.0, ESLint 10.16, typescript-eslint 8.74, `@types/node` 26.6.11.

## [1.11.1] UV-75, UV-76, UV-77, UV-78

### Changed
- Dependency update of backend and frontend. Frontend: MUI X 9.18, TipTap 3.35, i18next 27 and react-i18next 18, Vite 8.3.8, ESLint 10.15, Prettier 3.10, Playwright 1.65.1 (the Playwright image in the CI uses `v1.65.1-noble`) and patch updates. Backend: MailKit 5.0 (the check for SMTP authentication uses `SmtpClient.Capabilities.Contains(SmtpCapability.Authentication)`), HtmlSanitizer 11, Serilog.AspNetCore 11, QuestPDF 2026.9.2 and test tooling updates.
- **Not updated on purpose:** `CsvHelper` 33.1.0 (34 is a rewrite), `@fullcalendar/*` 6.1.22 (7 has no plugin releases), `typescript` 6.0.3 (7 is not supported by `typescript-eslint`), and everything that moved to major version 11 together with .NET 11 (`Microsoft.*` / `System.Security.Cryptography.Pkcs` 10.0.14, `Microsoft.Extensions.TimeProvider.Testing` 10.11.0, `@microsoft/signalr` 10.0.11, which belongs to the SignalR server of ASP.NET Core 10).

### Fixed
- UV-75: In the members table the action icons (view, edit, delete) moved out of the visible area when more rows were shown, because the table became wider than its container and had to be scrolled horizontally. The actions column is now pinned to the right edge of the table and always stays visible.
- UV-78: On iPhones the date picker of the embedded enrollment form opened as a modal dialog centered in the whole iframe. The iframe is as tall as the form, so the dialog usually landed outside the visible area. In the embedded form the date pickers now always use the desktop mode, so the calendar opens right at the date field.
- UV-76: In the member view dialog the calendar button of the date fields (birthday, start and end of studies, entry date, exit date, SEPA consent) could still be clicked and opened the date selection. `disabled` was only set on the text field of the date picker. Now it is set on the picker itself. The country dropdown had no `disabled` in view mode at all and could still be opened. It is now disabled as well.
- UV-77: A member was created twice when the save button of a submission was clicked more than once. Two parallel `POST /pending-self-enrollments/{id}/approve` calls both created a member (with the same member number) and the second one failed with a 500 when deleting the already deleted submission. The approval now claims the submission first inside a transaction, so a second call answers 404 and creates nothing. Creating a member and submitting the public form take a per-tenant PostgreSQL advisory lock, so parallel requests can no longer pass the duplicate check together or hand out the same member number. The save buttons of the member form and of the submission form are disabled while a request is running. **Duplicates that already exist have to be deleted by hand.**

## [1.11.0] UV-74

### Added
- UV-74: Legal information in the public enrollment form. Admins write a formatted text under "Website settings" → "Self-enrollment" → "Legal information". It is shown above the submit button of `/enroll` with a checkbox the applicant has to tick. As long as a text is set, `POST /self-enrollment` answers 400 without `legalAccepted: true`, and the time of the acceptance is stored in `PendingSelfEnrollments.legal_accepted_at`. The text is sanitized when it is saved and when it is served. Admin API: `GET`/`PUT /enroll-form-settings`.
- UV-74: The enrollment form can be embedded in other websites with `<div id="uv-enroll"></div>` and `<script src="https://<host>/embed.js" data-target="#uv-enroll" async></script>` (iframe on `/embed/enroll`, its height follows the content). Optional attributes: `data-theme="light|dark|auto"` (default `light`) and `data-max-width` (default 720px, `none` for full width). Only the domains listed under "Allowed domains" may embed the form (sent as CSP `frame-ancestors`). A wildcard needs at least two labels behind it (`https://*.example.org`). `GET /self-enrollment/embed-policy` has its own rate limit (`RateLimiting__SelfEnrollment__EmbedPolicyPermitLimit`, default 300 per 15 minutes and IP). **`nginx.conf` has two new locations (`/_embed_policy` and `/embed/enroll`, using `auth_request`) and must be updated together with the backend. Setups with their own proxy rules need the same two locations.**

### Changed
- UV-74: The switch "Self-enrollment" moved from `web_page_config` to the new table `enroll_form_settings` (the migration copies existing values and adds a unique index on `tenant_id`). `PUT /enroll-form-settings` saves switch, legal text and allowed domains in one request and sets the public base URL when the switch is turned on (it needs mail settings and a saved club name, otherwise 422). `PUT /web-page-config` only takes `pageName` and `logo`, `GET /web-page-config` no longer returns `selfEnrollmentEnabled`, and resetting the web page settings still switches self-enrollment off. `GET /self-enrollment/form-data` answers with `enabled`, so `/enroll` no longer depends on the general page config, and `GET /pending-self-enrollments` returns `selfEnrollmentEnabled` for the members page.
- UV-74: "Website settings" has two tabs: "Club" (club name, logo, save and reset) and "Self-enrollment" (the switch and, while it is on, the public link, legal text and embedding). Each tab saves only its own part, and the switch needs a saved club name.
- UV-74: The mail editor was split into a shared toolbar and editor setup (`components/richText/`). Its behavior is unchanged.

## [1.10.1] UV-69, UV-71, UV-72

### Added
- UV-71: Preparation for multi-tenancy, a single installation behaves as before. New table `Tenants` with a fixed default tenant, every table except `FirmwareVersions` and `FirmwareVersionNotifications` gets a column `tenant_id`. **The migration assigns all existing data to the default tenant, older backups can still be restored.** Queries are filtered by the current tenant, new rows are stamped with it, booking numbers and payment acknowledgements are unique per tenant, background jobs run once per tenant and the login token carries a `tenant_id` claim (tokens without it stay valid). The tenant is always the default tenant for now. Resolving it, managing tenants and tenant-specific backups, receipt folders and seed data are not part of this change.
- UV-72: First-time setup instead of a default administrator. A fresh installation has no user, the frontend shows a setup page (`GET /setup/status`, `POST /setup`) to create the first administrator. The request needs `SETUP_TOKEN` (in `.env`, generated by `docker-compose-ini.yml`, passed as `Setup__Token`). Without it the setup is locked. Both endpoints have their own rate limit (`RateLimiting__Setup__PermitLimit`, `RateLimiting__SetupStatus__PermitLimit`), `POST /setup` answers 409 as soon as any user exists, also a soft-deleted one.
- UV-69: Mail to the user when a login happens from a new device (browser without the long-lived cookie `uv_device`, of which only the hash is stored in the new table `UserDevices`). The mail (German and English) contains browser, operating system, IP address and time. With two-factor authentication it is sent right after the correct password. Nothing is sent for a user's first device, for users without email address or mail settings, and at most once per user and 15 minutes. IP address and user agent are neither stored nor logged and no location lookup is done.

### Changed
- Dependency update of backend and frontend: ASP.NET Core / EF Core 10.0.14, MailKit 4.18.2, Markdig 1.5.1, React 19, MUI 9, MUI X 9, Vite 8, `vite-plugin-pwa` 2, `pdfjs-dist` 6, `tesseract.js` 7, `uuid` 14, TipTap 3.32.2 and minor updates. The vendored workers in `frontend/public/pdfjs` and `frontend/public/tesseract` were replaced and must always match the library version. The Playwright image in the CI uses `v1.64.1`.
- **Not updated on purpose:** `CsvHelper` 33.1.0 (34 is a rewrite), `@fullcalendar/*` 6.1.22 (7 has no plugin releases) and `typescript` 6.0.3 (7 is not supported by `typescript-eslint`).
- UV-72: **The default user `Admin` with the password `admin123` is no longer created.** Existing installations keep their users and are no longer forced to change a default password. Change it by hand under "Profileinstellungen". The demo mode keeps its generated users. The e2e tests create the administrator through the setup endpoint (`TEST_SETUP_TOKEN`, `TEST_ADMIN_PASS`, `TEST_ADMIN_EMAIL`).
- UV-71: Update to Entity Framework Core 10 and Npgsql 10 (needed for named query filters).
- UV-71: **`UniVerein.DbMigrator` (MariaDB to PostgreSQL copier) was removed, because the MySQL driver has no release for Entity Framework Core 10.** The image `ghcr.io/uni-verein/univerein-db-migrator:1.4.0` stays available. New versions are not published.
- UV-71: **The update path from MariaDB (`v1.3.1` and earlier) moved to `legacy-update/`** with its own `docker-compose-update.yml` and README. The `docker-compose-update.yml` in the root only knows PostgreSQL and points to `legacy-update/README.md` when the compose file still uses MariaDB.

## [1.10.0] UV-29, UV-60, UV-64, UV-65, UV-66, UV-67, UV-68, UV-70

### Added
- UV-65: The membership fees page is now the income page "Einnahmen". The "Mitgliedsbeiträge" tab shows the SEPA fees, every further tab is a configurable income category ("Einnahmekategorien verwalten", e.g. "Spenden"). Admins and financial managers can add, edit, mark as paid, delete and (admins) restore incomes. Summary cards and a date range filter (default: current year) were added. The page works without a bank connection.
- UV-65: Payment acknowledgements ("Quittung"): a PDF with a consecutive number (`YYYY-NNNN`) for every paid fee or income. It is stored as issued. Afterwards the payment can no longer be changed.
- UV-65: EÜR export as spreadsheet (`GET /finance/eur?year=YYYY`, from 2020, admins and financial managers, button on the "Finanzauswertung" page) with the sheets "EÜR", "Stammdaten", "Journal", "Beitragsnachweis" and "Hinweise". The tax checks use the limits of the exported year (45,000 € until 2025, 50,000 € / 50,000 € / 100,000 € from 2026). Opening balances and the cash/bank reconciliation are empty cells to fill in by hand.
- UV-65: Income and receipt categories have a tax area ("Steuerlicher Bereich", editable by admins and financial managers), the bank connection settings an optional "Steuernummer". **The migration sets all existing categories to "Ideeller Bereich". Assign the areas before the first export.**
- UV-66: Demo: `docker-compose-demo.yml` builds nothing and needs no SQL dump. `VERSION` in `.env` selects the published images, `DEMO_DATA_PATH` is the data folder. With `Demo__Enabled=true` the backend wipes database and receipt files at every start and nightly at 03:00 UTC and generates sample data relative to the current date. Mails are caught by Mailpit at `/mail/`.
- UV-66: `GET /web-page-config` returns `demo`, so the published frontend image shows the demo hint without a `VITE_APP_DEMO` build.
- UV-67: Two-factor authentication (TOTP) under "Profileinstellungen" → "Sicherheit", with QR code and 10 recovery codes. With 2FA enabled `POST /auth/login` returns a challenge instead of a session, `POST /auth/login/2fa` completes the login. Wrong codes are locked out per address and per account (recovery codes still work during a lock). Admins can reset the 2FA of a user (`DELETE /users/{id}/2fa`). The secret is stored encrypted, optional setting `TwoFactor__Issuer`. Not available in demo mode. There is no recovery if the only admin loses device and recovery codes.
- UV-67: Logging out, changing the password and changing the 2FA end the sessions on all other devices (new column `Users.session_version`). **Everybody has to log in once again after the update.**
- UV-68: Stable booking numbers: `E-YYYY-NNNN` for fees and incomes, `A-YYYY-NNNN` for receipts, assigned when booked as paid, never changed or reused. Payments get an explicit payment date (default: today). EÜR, finance analytics and income summaries use it. `POST /contributions/{id}` and `POST /income/{id}` now take `{ "paid", "paymentDate" }` in the body instead of the query parameter `paid` (**API clients must send the body**), `POST /receipts/{id}/pay` and `POST /income` accept an optional `paymentDate`. Existing paid entries keep the date they were reported with before, so earlier figures do not move.

### Fixed
- UV-64: Backup restore: an uploaded SQL file can no longer run shell commands in the backend container (`psql` runs in restricted mode, needs PostgreSQL 17.6 or later and refuses the restore otherwise).
- UV-64: Demo mode on the server: backup download and restore answer 403 `DEMO_MODE_DISABLED`. Before, the demo mode only existed in the frontend, so anyone could use the admin-only restore.
- UV-64: Self-enrollment: all text fields have a maximum length and `POST /self-enrollment` rejects bodies above 32 KB. Requests above a body size limit (also receipt uploads) are answered with 413 instead of 500.
- UV-64: Receipt and income amounts are limited to 1,000,000. Before, receipts near the maximum decimal value made the finance analytics fail with HTTP 500. Amounts already stored above the limit are not changed.
- UV-64: CSV exports (receipts ZIP and member export) neutralize spreadsheet formulas (fields starting with `=`, `+`, `-`, `@`).
- UV-64: Receipt PDF preview: pages are rendered with a limited size, so a PDF with a huge page can no longer exhaust the browser. A tile that cannot be rendered shows a placeholder with the link to the original.
- UV-64: Mail settings: the SMTP/IMAP password must be entered again on every save, so the stored password cannot be redirected to another mail host.
- UV-65: Demo mode: the wipe of the database now needs an explicit `Demo__Enabled` of `true`, `1`, `yes` or `on`. Before, any other value (e.g. `disabled`) would have wiped a production database.
- UV-65: Income summaries assign paid amounts to the period by payment date. Paid incomes without a category are no longer left out.
- UV-65: A deleted contribution can no longer be marked as paid.

### Changed
- UV-29: The login token is kept in an httpOnly cookie (`uv_auth`) instead of the `localStorage`, so injected scripts can no longer read it. Cookie requests that change data carry the header `X-UV-CSRF`. `Authorization: Bearer` keeps working. New endpoints `GET /auth/me` and `POST /auth/logout`. `?access_token=` on `/backup`, `/receipts/export` and `/emailProgress` is no longer accepted (**API clients must send `Authorization: Bearer`**). **Everybody has to log in once again, and `nginx.conf` must be updated together with the images** (`X-Forwarded-Proto`).
- UV-60: The "Finanzauswertung" replaces the receipt analytics and compares income and expenses (overview, by month and category, category table). Only paid entries count, each in the month of its payment date, so the balance matches the EÜR. **Open receipts no longer appear in the expenses until they are paid.** Only admins and financial managers can open it. `GET /receipts/analytics` is replaced by `GET /finance/analytics`.
- UV-64: Mail settings: an encrypted connection (SSL enabled) is enforced (TLS on ports 465/993, STARTTLS otherwise). Before, the mailbox password could be sent in cleartext when STARTTLS was missing. **Mail servers without encryption no longer work with SSL enabled.** The test mail reports why it failed.
- UV-65: Paid fees are no longer deleted automatically after 14 days. Fees already removed this way are restored by the migration.
- UV-70: Financial managers can open "Beitragstarifverwaltung", "Einnahmekategorien verwalten" and "Belegkategorien verwalten" (the "Einstellungen" menu shows only these three entries for them) and create, edit and delete contribution plans, income categories and receipt categories like admins. `POST`, `PUT`/`PATCH` and `DELETE` on `/contribution-plans`, `/income-categories` and `/receipt-categories` are no longer admin-only.

## [1.9.1] UV-8, UV-10, UV-55, UV-57, UV-61, UV-63

### Added
- UV-58: Membership fees page: new columns for member number and membership status, and a filter by membership status.
- UV-57: Membership fees page: admins and financial managers can delete open fees (with confirmation), e.g. returned direct debits. Deleted fees are soft-deleted and logged. Admins can show and restore them.
- Audit log: user changes, creditor configuration, contribution plans, paid/open fees, SMTP/mail settings, backup restore and CSV member import are now logged. Passwords, IBAN/BIC and imported member data are not stored.

### Fixed
- Login lockout: the lockout is now counted per user name and client address instead of per account, so an attacker can no longer lock out a known user (e.g. `Admin`) permanently. IPv6 counts per /64 network, unknown user names are locked like known ones. The state is kept in memory and cleared by a backend restart.
- UV-10: Audit log: entries of deleted users are shown as "Deleted user" instead of being hidden.
- UV-61: Members page: switching the member category filter back to "Alle" shows all members again.
- UV-63: Deleted members and members whose exit date has passed are no longer billed (fee generation and SEPA export). A future exit date is still billed until that date.
- Self-enrollment: the SEPA mandate signature date is set by the server instead of the browser (`sepaConsent` is no longer accepted by `POST /self-enrollment`). HTML in applicant names is encoded in system e-mails and mass mail placeholders, name fields are limited to 100 characters.
- SEPA export: IBAN and creditor ID checks only accept the digits 0-9, so invalid IBANs can no longer break the `pain.008` file.
- Deleted members: users and financial managers can no longer read or change them via `PATCH`/`DELETE /members/{id}` (only admins can). A second delete no longer overwrites the original deletion time.
- Deleted or changed users: login tokens are now checked on every request against the current user and role (otherwise 401), instead of staying valid for up to 8 hours.
- The "new version available" e-mail was sent to the admins every hour when one admin had no e-mail address. Such admins are skipped now.
- UV-55: PWA icon on Android: the web manifest has the correct content type, and a monochrome icon is included for Android 16 themed icons. App icons are RGBA PNGs, the iOS icon is opaque.
- The English texts of the membership fees page were not shown because of a wrong translation key.

### Changed
- Client address behind a reverse proxy: `nginx.conf` no longer trusts `X-Forwarded-For` from the whole `172.16.0.0/12` range, which allowed bypassing rate limits and the login lockout and forging the IP of self-enrollments. Only Caddy of `docker-compose-tls.yml` is trusted (fixed address `172.31.250.2` in the network `edge`). **Installations with their own reverse proxy (README, option B)** must create the folder `trusted-proxies` next to the compose file and put `set_real_ip_from <proxy address>;` into a `.conf` file in it. The proxy must set `X-Forwarded-For` to the visitor address (nginx: `proxy_set_header X-Forwarded-For $remote_addr;`). Without it all visitors share one rate limit and one login lockout.
- Backend log: important actions (logins, user and member management, self-enrollment, CSV import/export, fees, SEPA exports, receipts, mail, calendar, backups, config, background jobs) are logged with IDs and the acting user's ID, plus failed token validation, forbidden access and rate limit hits. No personal data is logged any more (see `CONTRIBUTING.md`).
- Backend log: every request is logged once with status and duration. `/health` and the duplicate `REQUEST:` line (which leaked the calendar feed token) are gone. Failed backups/restores, unhandled exceptions (with stack trace), startup info and the hourly firmware check are logged properly. A leftover debug error on member updates is removed.

## [1.9.0] UV-6, UV-53, UV-54, UV-62

### Added
- UV-6: New club calendar ("Kalender") for event planning.
  - Every user can create events with a description, time or all-day, a location with address (with a map link), an online link and a colored category. Admins manage the categories under "Kalenderkategorien verwalten".
  - Events are visible to the whole club, only to invited users, or privately only to their owner (not even to admins).
  - Other users can be invited as attendees or co-editors. Co-editors can change the event together with the owner. If someone else saved in the meantime, the change is rejected with a reload hint instead of being silently overwritten.
  - Invited users answer with yes, maybe or no.
  - Events can repeat daily, weekly, monthly or yearly. They keep their local time across daylight saving time, and single dates can be cancelled.
  - Reminders can be sent from "at the start" up to one week before.
  - Users can subscribe to events and are notified about invitations, changes, deletions, replies and reminders. Notifications appear in the bell, which is now shown for every role, and by e-mail with an `.ics` invitation. Each kind of e-mail can be turned off in the profile settings. Notifications in the bell can be deleted one by one, and all already read ones can be deleted at once with "Gelesene löschen".
  - Every user can subscribe to their personal calendar in Apple Calendar, Google Calendar or Outlook through a secret webcal link that can be revoked at any time.
  - Admins can enable a public calendar. It shows single events or whole categories marked as public, without participants or other personal data, at `/calendar/public` and as a webcal feed. Optionally it is only reachable through a secret link.
  - The list view of the current month hides past events behind a "Vergangene Termine anzeigen" button, in the club calendar and in the public calendar.
  - On phones the bottom navigation shows "Kalender" instead of "Auswertung". The receipt analytics stay reachable through the menu.
  - Adds the migrations `AddCalendar`, `AddCalendarCollaboration`, `AddCalendarRecurrenceAndReminders` and `AddCalendarFeedsAndPublicCalendar`, the backend dependency `Ical.Net` and the frontend dependency `FullCalendar` (both MIT).

### Fixed
- UV-53: The description field in the receipt form is now full width and multi-line instead of a small single-line field, so longer descriptions fit.
- UV-54: The public self-enrollment form now has a proper title ("Bei Verein <Vereinsname> beitreten", or "Dem Verein beitreten" without a club name) and a subtitle addressed to the applicant. Previously it showed the title and text of the admin's "new member" dialog.
- UV-62: Admins can change their own username, e-mail and password again. Only an actual change of their own role is still rejected.

## [v1.8.4] UV-51

### Fixed
- UV-51: Opening "Mail" on an iPhone no longer shows a blank white screen.
- Errors on a page now show a message with a reload button instead of a blank screen. The navigation stays usable.
- After a deploy, an open app reloads once if a page file of the old version is missing.

## [v1.8.3] UV-48, UV-49, UV-50

### Changed
- The frontend Docker image is built with Node 24 (`node:24-alpine`) instead of Node 20, which has been end-of-life since April 2026. This matches the Node version used in CI. The runtime image is unchanged (nginx).

### Fixed
- UV-48: The icons in the mobile bottom navigation are aligned again. Inactive tabs hid their label only visually, so "SEPA Export" wrapped to two lines and pushed the bank icon up. All tabs now show a short, single-line label (e.g. "SEPA", "Mail", "Auswertung") and the active tab no longer shifts.
- UV-49: The user management no longer overflows the screen on mobile: the long "Benachrichtigungseinstellungen" tab label widened the whole page, it is now shortened to "Benachrichtigungen", the tabs scroll if space runs out, and the tab indicator stays inside the rounded corners.
- UV-50: The SEPA export (`pain.008.001.08`) follows the EPC rules for SDD Core 2025 and the address rules from 15 November 2026: addresses are fully structured, text uses the SEPA character set (e.g. `ä` → `ae`), and every transaction gets a unique ID. Members without a BIC are exported as `NOTPROVIDED` instead of being skipped, the club's BIC, IBANs and creditor identifier are checked including check digits. An export without collectible contributions returns a message instead of an empty file.

## [v1.8.2] UV-17, UV-24, UV-26, UV-30, UV-47

### Changed
- UV-24: The sidebar shows the club logo from the general settings in the top-left corner, both expanded and collapsed. Previously it showed the first letter of the club name, which is still used when no logo is uploaded.

### Security
- UV-17: Mail bodies sent via `/mail/send` are sanitized server-side with `HtmlSanitizer`. Only the formatting the mail editor can produce is kept (text, headings, lists, links, images, color and alignment). Scripts, event handlers, `javascript:` links, forms and iframes are removed, and `data:` URLs are only allowed for inline images, not SVG. Markdown release notes in firmware update mails no longer render raw HTML (`DisableHtml()`).
- UV-26: Member IBANs are only returned in full to ADMIN and FINANCIAL_MANAGER. The USER role now gets them masked except for the last 6 characters (member list, member create/update responses and the "Ausstehende Mitglieder" review queue), so they can still check whether an IBAN is correct and replace it with a new one. A masked IBAN sent back to the API is treated as unchanged and never stored.
- UV-30: Changing your own password now requires the current password, both in the profile settings and when an admin edits their own account in the user management. The field is shown as soon as the edit dialog opens. Wrong attempts count towards the login lockout. Admins can still reset other users' passwords without it.

### Fixed
- UV-47: The mail settings have a new optional "Absendername" (sender name) field that recipients see as the sender, e.g. `Vorstand <vorstand@verein.de>`. Previously the "Absender Email (From)" value was used as both name and address, so entering a name there made sending fail. The sender email field now only accepts a valid address. Adds the migration `AddMailFromName`. Existing settings keep working with an empty name.

## [v1.8.1] UV-18, UV-25, UV-27, UV-28, UV-31, UV-32, UV-33, UV-34, UV-35, UV-37, UV-38, UV-39, UV-40, UV-41, UV-42, UV-43, UV-44, UV-45, UV-46

### Added
- UV-27: Added `docker-compose-tls.yml` + `Caddyfile` for automatic HTTPS via Let's Encrypt, now the recommended installation path. The self-update flow supports both compose files.
- UV-42: Added `npm audit` to CI and Dependabot for npm, NuGet, Docker and GitHub Actions.

### Changed
- UV-40: `Serilog.Sinks.File` pinned to stable `7.0.0`, unused `BCrypt.Net-Next` removed.

### Security
- UV-25: The default admin account is only seeded when no users exist, its default password must be changed on first login, and admins can no longer delete themselves or change their own role.
- UV-28: CORS origins are configured via `Cors:AllowedOrigins` (empty in production) instead of allowing any `localhost` origin. `AllowCredentials()` removed.
- UV-31: Added an IP-based rate limiter to `/auth/login`.
- UV-32: Receipt uploads are validated by magic bytes instead of the client `Content-Type` (SVG and unknown formats rejected), downloads send `nosniff` and `Content-Disposition: attachment`.
- UV-33: Both nginx configs send security headers (CSP, `X-Frame-Options`, `nosniff`, `Referrer-Policy`, `Permissions-Policy`).
- UV-34: `X-Real-IP` is only trusted from private/internal networks, so IP-based rate limits can no longer be spoofed.
- UV-35: Self-enrollment confirmation links use a stored `PublicBaseUrl` instead of the request's `Host` header, preventing phishing links via forged hosts.
- UV-37: All containers run as non-root users, with `cap_drop: [ALL]` and `no-new-privileges` where possible. No manual migration steps required.
- UV-38: DB passwords are now randomly generated by the init script, which no longer prints secret values to the log.
- UV-39: `.env.example` no longer ships a real `CRYPTO_KEY`/`HMAC_KEY`, only placeholders.
- UV-41: Endpoints now require authentication by default (`FallbackPolicy`), intentionally public ones are marked `[AllowAnonymous]`.
- UV-43: Request body limit reduced from 10 GB to 100 MB globally, only `/api/backup/restore` keeps 10 GB (nginx and Kestrel). Receipt files and the member CSV import are capped at 10 MB per file, oversized PDFs are rejected client-side.
- UV-44: Login no longer allows username enumeration via response timing, and no longer logs raw usernames.
- UV-45: Failed login attempts expire after 15 minutes, and the lockout is capped at 15 minutes instead of 24 hours.

### Fixed
- UV-18: Fixed a blank screen after login caused by stale lazy-loaded chunks. The app now reloads automatically when a new service worker takes over.
- UV-46: The firmware-update hint now compares real versions and only shows when a newer version actually exists.

## [v1.8.0] UV-19, UV-20, UV-21, UV-22, UV-23

### Added
- UV-21: Self-enrollment (UV-13) is now hardened for permanent use: the public form no longer creates a member directly, but requires email confirmation (48h link) before entering an "Ausstehende Mitglieder" review queue, where any logged-in user can approve or reject it. Applicants provide a "Motivation" text plus required IBAN/BIC instead of self-assigning a category, which a reviewer assigns on approval. Also adds per-IP rate limiting, stricter email validation, a mail-settings prerequisite before enabling self-enrollment, a mobile-friendly pending-members view, and various UX/validation fixes.
- UV-22: Any logged-in user, regardless of role, can now opt in (off by default) to an email notification whenever a new self-enrollment is confirmed and ready for review, via a new toggle in their notification settings. The mail is sent to every subscribed user, not just a single fixed address.

### Changed
- UV-20: Cleared out every remaining frontend ESLint/TypeScript warning: `any`-typed props, state, and API helpers (`api`/`apiFile`, `AuditLog`, `Contribution`/`ContributionInfo`, SignalR payloads, TipTap's `toggleUnderline`, the iOS `navigator.standalone` check, …) were replaced with concrete types. Data-loading functions used inside `useEffect` are now wrapped in `useCallback` and listed in their effect's dependency array instead of being omitted, and the `useCallback`-plus-`@ts-expect-error`-wrapped `lodash.debounce` calls (Members, Receipts, Sepa, Contributions, RecipientList) were replaced with properly typed `useMemo`-based debouncing so no dependency is silently dropped.
- UV-20: Every remaining unavoidable `setState` call inside an effect body (token/session checks, responsive layout resets, debounced search effects, etc.) is now explicitly annotated with `// eslint-disable-next-line react-hooks/set-state-in-effect` instead of triggering a warning.
- UV-20: `PageConfigContext`, `SnackbarContext`, and `ThemeModeContext` each had their hook (`usePageConfig`/`useSnackbar`/`useThemeMode`) and context object moved out into a dedicated `hooks/use*.ts` file, so the `*Context.tsx` files only export the provider component — this satisfies `react-refresh/only-export-components`, which flagged them for exporting non-component values alongside a component. `MuiIcons.tsx`'s `loadAllIcons` helper was split out into `utils/iconLoader.ts` for the same reason.
- UV-20: The dashboard now reads the logged-in user's name/role/id from the JWT synchronously via a lazy `useState` initializer instead of after mount via an effect, avoiding an initial render with an empty user before the token is parsed.

### Fixed
- UV-23: A regular user could soft-delete their own receipt even after a Financial Manager/Admin had already marked it as paid, since the delete endpoint only checked receipt ownership and never its paid status (unlike editing, which was already locked once paid). Deleting a paid receipt as a non-privileged user now returns 403 Forbidden and the delete button is hidden for it in the UI. Admins and Financial Managers can still delete paid receipts.
- UV-19: Independently of the above, focusing then blurring an empty outlined field (label shrinking then unshrinking) left a stray fragment of the old border visible in Safari until something else forced a repaint (hovering the field, resizing the window) - a known, still-open WebKit rendering bug in MUI's `notchedOutline`/`legend` mechanism ([mui/material-ui#46891](https://github.com/mui/material-ui/issues/46891)). Fixed globally via the theme with the community-verified workaround: forcing the notch's `<legend>` to stay `visibility: visible` under `@supports (-webkit-appearance: none)`, scoping it to WebKit-based browsers.
- UV-20: Audit log table and card rows were all keyed on `l.id`, a field `AuditLog` entries don't have (it only surfaced once the `any` typing was removed). They're now keyed on `` `${l.timestamp}-${index}` ``, giving React stable, non-colliding keys instead of every row sharing the same `undefined` key.

## [v1.7.0] UV-13

### Added
- Self-enrollment: prospective members can now sign themselves up through a public form, without needing an account. Fields that are admin-only or set automatically (task within the club, entry/exit date, SEPA consent) are hidden from the form and forced server-side regardless of what the request body contains (task is always "Member", entry date and SEPA consent are set to "now"). Duplicate email addresses/IBANs are rejected the same way as when an admin creates a member.
- A "Self-enrollment" toggle in the general club settings enables/disables the public form, together with a button to copy its shareable link. While disabled, both the public page and its `/self-enrollment/form-data` endpoint serve nothing.

### Changed
- Member-creation logic (duplicate detection, member-number assignment, contribution-plan/member-category validation) was consolidated into a shared `MemberService.CreateMemberAsync`, now used by both the admin "create member" endpoint and self-enrollment instead of being duplicated across the two.
- The `/member-categories`, `/contribution-plans`, and `/self-enrollment/form-data` endpoints now share their EF Core query logic through a new `ReferenceDataService` instead of each maintaining its own copy of the same projection.
- `frontend/nginx.conf` now serves the SPA with a `try_files` fallback to `index.html`, so a directly opened or shared self-enrollment link resolves correctly instead of a 404 status code.

### Fixed
- Bumped `fast-uri` (via a `package.json` override on its transitive dependency) and `@tiptap/*` to close four High-severity SSRF/host-confusion advisories and one Moderate-severity prototype-pollution-to-XSS advisory reported by Dependabot.

## [v1.6.0] UV-16

### Added
- Receipt notifications: Financial Managers now receive an email whenever a new receipt is submitted by a regular user or an admin, enabled by default and configurable via a new "Notification settings" tab in their own account settings (visible to every role as a placeholder for future settings, but the receipt-notification toggle itself only shows for Financial Managers). A Financial Manager is never notified about a receipt they submit themselves. Backed by a new generic per-user settings table (type + enabled flag) designed to hold further notification/preference types in the future without further schema changes.

## [v1.5.0] UV-7

### Added
- Receipt management: any user can submit a receipt (amount, date, optional category/vendor/description, and one or more photo/PDF attachments) from the new "Receipts" page. Admins and Financial Managers see and manage everyone's receipts (with a "submitted by" column), can set/confirm the payment method, mark receipts as paid, and soft-delete/restore/permanently delete them, while regular users can only edit or delete their own unpaid receipt within 15 minutes of submitting it. The list supports filtering by date range, category, and paid/open status (plus showing deleted receipts for Admins), and privileged roles can export the currently filtered receipts as a ZIP containing a CSV plus all attached files.
- On-device OCR when attaching a receipt photo or PDF: the amount and date fields are auto-filled by scanning the attachment locally in the browser (German amount/date recognition, no server round-trip) if they haven't already been filled in manually. On installed PWAs a dedicated camera-capture button is offered alongside the regular file picker.
- Receipt categories: a new "Receipt categories" settings page (Admin) to create and delete the categories used to tag and group receipts. A category can't be deleted while still assigned to an active receipt.
- Receipt analytics page (Admin/Financial Manager): year-scoped charts of spending broken down by category: a stacked monthly bar chart, a category breakdown pie chart with the yearly total in the center, and a year-over-year totals chart.
- Full system backup: the Backup page can now also download a full backup (`Verein_Backup_Full_<date>.zip`) containing both the database dump and every uploaded receipt file, and restore accepts either a plain `.sql` dump or such a full `.zip` backup.

### Changed
- Backup downloads are now streamed directly to the response instead of being written to a temporary file first and served afterwards.
- `nginx.conf`'s `client_max_body_size` was raised from 50M to 10G and proxy buffering/timeouts were relaxed, to allow the new large receipt exports/full backups to pass through. Access logs now strip the query string so the download link's access token isn't written to disk.
- `docker-compose*.yml` gained a `./receipts:/app/receipts` volume so uploaded receipt files persist across container restarts/updates.

### Fixed
- The demo-login dialog's helper text and account labels were using the theme's `text.secondary`/`text.primary` tokens, which turn light-colored in dark mode and became illegible against the dialog's always-light amber background. They're now fixed dark colors matching that background.

## [v1.4.0] UV-5, UV-12

### Added
- Dark mode: the app follows the OS/browser color scheme (`prefers-color-scheme`) by default, or can be set manually to light/dark via a toggle next to the language switcher in the top bar. The choice is persisted in `localStorage` and survives reloads. As part of this, surfaces that were previously hardcoded to light-mode colors (the main content background, table headers, the Backup/EmailEditor/SendProgress panels, the top bar, the login page's background gradient and fallback lock icon) were made theme-aware, a lighter shade of the brand blue is used for `primary.main` in dark mode to keep focus rings/labels/buttons legible, and the login page's logo/icon now has a subtle border in both themes.
- `UniVerein.DbMigrator`, a new console tool published as `ghcr.io/uni-verein/univerein-db-migrator`, that copies all tables (including soft-deleted rows) from an existing MariaDB database into a fresh PostgreSQL database in foreign-key-safe order, verifying row counts per table.

### Changed
- Replaced MariaDB with PostgreSQL (`postgres:17-alpine`) across every `docker-compose*.yml`, the backend's EF Core provider (Pomelo → Npgsql), and the backup service (`mariadb-dump`/`mariadb` → `pg_dump`/`psql`).
- `docker-compose-update.yml` now detects whether the running stack is still on MariaDB. If so, it first updates installations that aren't yet on `v1.3.1` to that version (unchanged, MariaDB-only behavior). Once an installation is on `v1.3.1` with MariaDB, the next update migrates the database (schema and data) to PostgreSQL and switches the whole stack over, including backups. Already-PostgreSQL installations keep updating exactly as before.
- The MariaDB → PostgreSQL cutover runs against an isolated, temporary PostgreSQL instance so the live MariaDB container keeps serving until the copy is verified complete. On success the old MariaDB container is stopped (its data volume is kept, not deleted) and a copy of the pre-migration `docker-compose-prod-image.yml` is kept as `docker-compose-prod-image.yml.mariadb-backup` for the duration of the update, for manual rollback, then removed automatically once the stack has restarted successfully on PostgreSQL. On failure, the migration attempt is cleaned up and the MariaDB installation is left completely untouched.

### Fixed
- On local dev the frontend always showed the demo-mode login dialog regardless of `VITE_APP_DEMO`'s actual value: the build-time flag (a string) was used directly as a boolean instead of compared against `'true'`, so any explicitly set value — including `"false"` — was truthy.

## [v1.3.1] UV-11

### Changed
- The frontend's page components (Mail, Members, Sepa, Contributions, user/link/contribution-plan/email/creditor/general/member-category config, Audit, Backup) are now lazily loaded on demand instead of bundled into the initial JavaScript payload, cutting the main bundle from ~1.4 MB to ~577 kB.
- The icon picker ("Symbol auswählen") now caps the number of rendered icon tiles at 250 and prompts the user to refine their search for more, instead of mounting all ~8600 icons at once — this previously froze the UI for over a second every time the dialog was reopened.
- The icon picker now waits for icons to be fully loaded/cached before revealing the grid, showing a loading spinner in the meantime instead of an empty or partially populated dialog.
- `IconPickerDialog.tsx` no longer redundantly dynamically imports `muiIcons` for `loadIconNames` when it already imports it statically elsewhere, resolving a Vite build warning and allowing the module to be chunked correctly.
- GitHub Actions' `enforce-source-branch` CI job now also runs for pull requests targeting `development`, so merging `main` back into `development` isn't blocked by a status check that previously only evaluated (and could report) PRs targeting `main`.
- Bumped the `brace-expansion` npm override to `^5.0.8` to close a high-severity ReDoS advisory (GHSA, exponential-time expansion of consecutive non-expanding `{}` groups). The previous override version had drifted out of sync with the lockfile and a duplicate vulnerable copy remained nested under `filelist`.

### Fixed
- Vite's chunk-size warning for the `@mui/icons-material` barrel (loaded on demand by the icon picker) is now suppressed via `chunkSizeWarningLimit`, since that chunk is expected to be large and is never part of the initial page load.

## [v1.3.0] UV-4

### Added
- Name search in the Broadcast email "Recipient" tab: recipients can now be filtered by first or last name, in addition to the existing member category filter.

### Changed
- `backend`, `frontend`, and `proxy` now have proper health checks (previously only the database did), and each service waits for its dependencies to be actually ready (`service_healthy`) instead of just started, across all `docker-compose*.yml` files.
- CI now fails immediately with container logs attached when the stack doesn't become healthy in time, instead of silently continuing on to the Playwright tests and failing there with no diagnostics.
- Increased the database health check's retry budget to tolerate occasional slow first-time initialization on CI runners.
- `.env.example` now lists `BACKUP_PATH`, matching every value `docker-compose-ini.yml` generates.

### Fixed
- The broadcast email recipient category dropdown showed the raw translation key instead of the category name for custom (non-default) member categories.
- `proxy` container could stay unhealthy indefinitely because its health check resolved `localhost` to IPv6 while `nginx.conf` only listens on IPv4.
- Backend Docker image build occasionally failing due to transient package-mirror errors during `apt-get install`.

## [v1.2.0] UV-3

### Added
- Progressive Web App (PWA) support: the app can be installed to the home screen with a fully offline-capable app shell (service worker with navigation fallback, web manifest, immediate background updates) — the cached UI still loads even without a network connection or while the server is temporarily unreachable.
- Mobile-optimized layout: a hamburger menu with bottom navigation (respecting the safe area on devices with rounded corners/a home indicator) replaces the desktop sidebar on smartphones, tables become cards or a compact single-column layout with wrap-safe pagination, dialogs open full-screen, and filter bars stack vertically on narrow screens.
- Offline indicator on the login screen: shows "You're offline" whenever the browser has no connection or the server can't be reached, clearing automatically once reachability returns.

### Changed
- Refactored the frontend page components: extracted mobile-specific views (Audit log entries, member list) and the sidebar navigation into dedicated, reusable components for better maintainability.
- Extracted the create/edit dialogs (contribution plans, users, member categories, links, import errors) into standalone components and grouped all dialog components under `src/components/dialogs`.
- Extracted a shared `ResponsiveTablePagination` component used by every paginated table (Members, Mail recipients, SEPA, Contributions, Audit).
- Applied consistent Prettier formatting across the frontend codebase.
- The "Update Third-Party Notices" workflow now runs on feature branches instead of `main`, so it can commit its generated notices without hitting the protected `main` branch.
- `docker-compose-ini.yml` no longer requires manually bumping a hardcoded `VERSION` value before merging. It now automatically fetches the latest GitHub release and writes it into `.env` on every init run.

### Fixed
- Language switch button requiring two clicks before the language actually changed on first use.
- Init script (`docker-compose-ini.yml`) leaving duplicate `VERSION` lines in `.env` because `sed -i` failed silently against the single-file bind mount.

## [v1.1.0] UV-2

### Added
- Automatic firmware update check that compares the installed version against the latest GitHub release.
- Email notification to admins when a new firmware version is available.
- Notification endpoint and a notification bell in the frontend to surface available firmware updates.

### Changed
- Renamed the backend `Data` folder to `Models` for clearer project structure.

### Fixed
- Corrected the user mail used for sending notifications.
- Fixed new members occasionally being assigned a member number that was already in use by an existing member. [double member numbers](https://github.com/uni-verein/uni-verein/issues/4)

using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniVerein.DAL.Migrations
{
    /// <inheritdoc />
    [ExcludeFromCodeCoverage]
    public partial class MultiTenancyHardening : Migration
    {
        private const string Postgres = "Npgsql.EntityFrameworkCore.PostgreSQL";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            bool postgres = ActiveProvider == Postgres;

            if (postgres)
            {
                migrationBuilder.Sql(@"
DO $$
DECLARE
    r record;
    problems text := '';
BEGIN
    FOR r IN
        SELECT 'CreditorConfigs' AS table_name, tenant_id, count(*) AS row_count
        FROM ""CreditorConfigs"" WHERE deleted_at IS NULL GROUP BY tenant_id HAVING count(*) > 1
        UNION ALL
        SELECT 'web_page_config', tenant_id, count(*)
        FROM web_page_config WHERE deleted_at IS NULL GROUP BY tenant_id HAVING count(*) > 1
        UNION ALL
        SELECT 'MailSettings', tenant_id, count(*)
        FROM ""MailSettings"" WHERE deleted_at IS NULL GROUP BY tenant_id HAVING count(*) > 1
        UNION ALL
        SELECT 'CalendarSettings', tenant_id, count(*)
        FROM ""CalendarSettings"" WHERE deleted_at IS NULL GROUP BY tenant_id HAVING count(*) > 1
    LOOP
        problems := problems || format(E'\n  %s: tenant %s has %s active rows', r.table_name, r.tenant_id, r.row_count);
    END LOOP;

    IF problems <> '' THEN
        RAISE EXCEPTION 'UV-82: the migration MultiTenancyHardening stopped, nothing was changed. These tables may hold only one active row per tenant:%', problems
            USING HINT = 'Keep one row per table and tenant and soft-delete or remove the others (set deleted_at), then start the application again.';
    END IF;
END $$;");

                migrationBuilder.Sql(
                    "DROP INDEX CONCURRENTLY IF EXISTS \"IX_AuditLogs_tenant_id_created_at\";",
                    suppressTransaction: true);
                migrationBuilder.Sql(
                    "CREATE INDEX CONCURRENTLY \"IX_AuditLogs_tenant_id_created_at\" ON \"AuditLogs\" (tenant_id, created_at DESC);",
                    suppressTransaction: true);
                migrationBuilder.Sql(
                    "DROP INDEX CONCURRENTLY IF EXISTS \"IX_Notifications_tenant_id_user_id_created_at\";",
                    suppressTransaction: true);
                migrationBuilder.Sql(
                    "CREATE INDEX CONCURRENTLY \"IX_Notifications_tenant_id_user_id_created_at\" ON \"Notifications\" (tenant_id, user_id, created_at DESC);",
                    suppressTransaction: true);
                migrationBuilder.Sql(
                    "DROP INDEX CONCURRENTLY IF EXISTS \"IX_Notifications_user_id\";",
                    suppressTransaction: true);
                migrationBuilder.Sql(
                    "CREATE INDEX CONCURRENTLY \"IX_Notifications_user_id\" ON \"Notifications\" (user_id);",
                    suppressTransaction: true);

                migrationBuilder.Sql(@"
DO $$
DECLARE
    r record;
BEGIN
    FOR r IN
        SELECT table_schema, table_name
        FROM information_schema.columns
        WHERE column_name = 'tenant_id'
          AND column_default IS NOT NULL
          AND table_schema = current_schema()
    LOOP
        EXECUTE format('ALTER TABLE %I.%I ALTER COLUMN tenant_id DROP DEFAULT', r.table_schema, r.table_name);
    END LOOP;
END $$;");
            }

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_tenant_id",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_CalendarEvents_start_at_series_end_at",
                table: "CalendarEvents");

            migrationBuilder.DropIndex(
                name: "IX_CalendarEvents_tenant_id",
                table: "CalendarEvents");

            migrationBuilder.DropIndex(
                name: "IX_Contributions_tenant_id",
                table: "Contributions");

            migrationBuilder.DropIndex(
                name: "IX_Incomes_tenant_id",
                table: "Incomes");

            migrationBuilder.DropIndex(
                name: "IX_Members_tenant_id",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_tenant_id",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_user_id_read_at",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_tenant_id",
                table: "Receipts");

            migrationBuilder.AddColumn<bool>(
                name: "is_default",
                table: "ContributionPlans",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(
                "UPDATE \"ContributionPlans\" SET is_default = TRUE " +
                "WHERE id = '46481ead-eb3c-4977-a3dc-805af9bd2e8c' AND deleted_at IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_ContributionPlans_tenant_id_default",
                table: "ContributionPlans",
                column: "tenant_id",
                unique: true,
                filter: "is_default AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CreditorConfigs_tenant_id_active",
                table: "CreditorConfigs",
                column: "tenant_id",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WebPageConfigs_tenant_id_active",
                table: "web_page_config",
                column: "tenant_id",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MailSettings_tenant_id_active",
                table: "MailSettings",
                column: "tenant_id",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CalendarSettings_tenant_id_active",
                table: "CalendarSettings",
                column: "tenant_id",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Members_tenant_id_member_number",
                table: "Members",
                columns: new[] { "tenant_id", "member_number" });

            migrationBuilder.CreateIndex(
                name: "IX_Contributions_tenant_id_member_id",
                table: "Contributions",
                columns: new[] { "tenant_id", "member_id" });

            migrationBuilder.CreateIndex(
                name: "IX_Contributions_tenant_id_due_date",
                table: "Contributions",
                columns: new[] { "tenant_id", "due_date" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_tenant_id_receipt_date",
                table: "Receipts",
                columns: new[] { "tenant_id", "receipt_date" });

            migrationBuilder.CreateIndex(
                name: "IX_Incomes_tenant_id_income_date",
                table: "Incomes",
                columns: new[] { "tenant_id", "income_date" });

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvents_tenant_id_start_at_series_end_at",
                table: "CalendarEvents",
                columns: new[] { "tenant_id", "start_at", "series_end_at" });

            if (!postgres)
            {
                migrationBuilder.CreateIndex(
                    name: "IX_AuditLogs_tenant_id_created_at",
                    table: "AuditLogs",
                    columns: new[] { "tenant_id", "created_at" },
                    descending: new[] { false, true });

                migrationBuilder.CreateIndex(
                    name: "IX_Notifications_tenant_id_user_id_created_at",
                    table: "Notifications",
                    columns: new[] { "tenant_id", "user_id", "created_at" },
                    descending: new[] { false, false, true });

                migrationBuilder.CreateIndex(
                    name: "IX_Notifications_user_id",
                    table: "Notifications",
                    column: "user_id");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_tenant_id_created_at",
                table: "AuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_CalendarEvents_tenant_id_start_at_series_end_at",
                table: "CalendarEvents");

            migrationBuilder.DropIndex(
                name: "IX_CalendarSettings_tenant_id_active",
                table: "CalendarSettings");

            migrationBuilder.DropIndex(
                name: "IX_ContributionPlans_tenant_id_default",
                table: "ContributionPlans");

            migrationBuilder.DropIndex(
                name: "IX_Contributions_tenant_id_due_date",
                table: "Contributions");

            migrationBuilder.DropIndex(
                name: "IX_Contributions_tenant_id_member_id",
                table: "Contributions");

            migrationBuilder.DropIndex(
                name: "IX_CreditorConfigs_tenant_id_active",
                table: "CreditorConfigs");

            migrationBuilder.DropIndex(
                name: "IX_Incomes_tenant_id_income_date",
                table: "Incomes");

            migrationBuilder.DropIndex(
                name: "IX_MailSettings_tenant_id_active",
                table: "MailSettings");

            migrationBuilder.DropIndex(
                name: "IX_Members_tenant_id_member_number",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_tenant_id_user_id_created_at",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_user_id",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_tenant_id_receipt_date",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_WebPageConfigs_tenant_id_active",
                table: "web_page_config");

            migrationBuilder.DropColumn(
                name: "is_default",
                table: "ContributionPlans");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_tenant_id",
                table: "AuditLogs",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvents_start_at_series_end_at",
                table: "CalendarEvents",
                columns: new[] { "start_at", "series_end_at" });

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvents_tenant_id",
                table: "CalendarEvents",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_Contributions_tenant_id",
                table: "Contributions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_Incomes_tenant_id",
                table: "Incomes",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_Members_tenant_id",
                table: "Members",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_tenant_id",
                table: "Notifications",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_user_id_read_at",
                table: "Notifications",
                columns: new[] { "user_id", "read_at" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_tenant_id",
                table: "Receipts",
                column: "tenant_id");
        }
    }
}

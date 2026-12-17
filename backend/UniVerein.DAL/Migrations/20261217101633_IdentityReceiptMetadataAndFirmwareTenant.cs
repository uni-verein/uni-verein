using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UniVerein.DAL.Migrations
{
    /// <inheritdoc />
    [ExcludeFromCodeCoverage]
    public partial class IdentityReceiptMetadataAndFirmwareTenant : Migration
    {
        private const string Postgres = "Npgsql.EntityFrameworkCore.PostgreSQL";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "password_hash",
                table: "Users",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AddColumn<string>(
                name: "concurrency_stamp",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "normalized_email",
                table: "Users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "normalized_user_name",
                table: "Users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "security_stamp",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            if (ActiveProvider == Postgres)
            {
                migrationBuilder.Sql(@"
UPDATE ""Users""
SET security_stamp = replace(gen_random_uuid()::text, '-', ''),
    concurrency_stamp = replace(gen_random_uuid()::text, '-', '')
WHERE security_stamp IS NULL OR concurrency_stamp IS NULL;");

                migrationBuilder.Sql(@"
UPDATE ""Users"" SET normalized_user_name = upper(username) WHERE normalized_user_name IS NULL;");

                migrationBuilder.Sql(@"
DO $$
DECLARE
    r record;
    problems text := '';
BEGIN
    FOR r IN
        SELECT tenant_id, normalized_user_name, string_agg(username, ', ' ORDER BY username) AS names
        FROM ""Users"" WHERE deleted_at IS NULL
        GROUP BY tenant_id, normalized_user_name HAVING count(*) > 1
    LOOP
        problems := problems || format(E'\n  tenant %s: %s', r.tenant_id, r.names);
    END LOOP;

    IF problems <> '' THEN
        RAISE EXCEPTION 'UV-91: the migration IdentityReceiptMetadataAndFirmwareTenant stopped, user names are no longer case sensitive and these active users only differ in upper and lower case:%', problems
            USING HINT = 'Rename or delete all but one of these users (Users.username or Users.deleted_at, with the old version of the application or directly in the database), then start the application again.';
    END IF;
END $$;");
            }

            migrationBuilder.AddColumn<string>(
                name: "sha256",
                table: "ReceiptFiles",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "size_bytes",
                table: "ReceiptFiles",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "storage_key",
                table: "ReceiptFiles",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "storage_kind",
                table: "ReceiptFiles",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "uploaded_at",
                table: "ReceiptFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                table: "FirmwareVersionNotifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE \"FirmwareVersionNotifications\" SET tenant_id = COALESCE(" +
                "(SELECT u.tenant_id FROM \"Users\" u WHERE u.id = \"FirmwareVersionNotifications\".user_id), " +
                "'0f1c2d3e-4a5b-4c6d-8e7f-9a0b1c2d3e4f');");

            migrationBuilder.AlterColumn<Guid>(
                name: "tenant_id",
                table: "FirmwareVersionNotifications",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "UserClaims",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    claim_type = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    claim_value = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserClaims", x => x.id);
                    table.ForeignKey(
                        name: "FK_UserClaims_Tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "Tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserClaims_Users_user_id",
                        column: x => x.user_id,
                        principalTable: "Users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_tenant_id_normalized_email",
                table: "Users",
                columns: new[] { "tenant_id", "normalized_email" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Users_tenant_id_normalized_user_name",
                table: "Users",
                columns: new[] { "tenant_id", "normalized_user_name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FirmwareVersionNotifications_tenant_id",
                table: "FirmwareVersionNotifications",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaims_tenant_id",
                table: "UserClaims",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaims_user_id",
                table: "UserClaims",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_FirmwareVersionNotifications_Tenants_tenant_id",
                table: "FirmwareVersionNotifications",
                column: "tenant_id",
                principalTable: "Tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FirmwareVersionNotifications_Tenants_tenant_id",
                table: "FirmwareVersionNotifications");

            migrationBuilder.DropTable(
                name: "UserClaims");

            migrationBuilder.DropIndex(
                name: "IX_Users_tenant_id_normalized_email",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_tenant_id_normalized_user_name",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_FirmwareVersionNotifications_tenant_id",
                table: "FirmwareVersionNotifications");

            migrationBuilder.DropColumn(
                name: "concurrency_stamp",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "normalized_email",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "normalized_user_name",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "security_stamp",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "sha256",
                table: "ReceiptFiles");

            migrationBuilder.DropColumn(
                name: "size_bytes",
                table: "ReceiptFiles");

            migrationBuilder.DropColumn(
                name: "storage_key",
                table: "ReceiptFiles");

            migrationBuilder.DropColumn(
                name: "storage_kind",
                table: "ReceiptFiles");

            migrationBuilder.DropColumn(
                name: "uploaded_at",
                table: "ReceiptFiles");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "FirmwareVersionNotifications");

            migrationBuilder.AlterColumn<string>(
                name: "password_hash",
                table: "Users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(255)",
                oldMaxLength: 255);
        }
    }
}

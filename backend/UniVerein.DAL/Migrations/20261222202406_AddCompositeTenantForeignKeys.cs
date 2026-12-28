using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniVerein.DAL.Migrations
{
    /// <inheritdoc />
    [ExcludeFromCodeCoverage]
    public partial class AddCompositeTenantForeignKeys : Migration
    {
        private const string Postgres = "Npgsql.EntityFrameworkCore.PostgreSQL";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (ActiveProvider == Postgres)
            {
                migrationBuilder.Sql(@"
DO $$
DECLARE
    r record;
    problems text := '';
BEGIN
    FOR r IN
        SELECT * FROM (
            SELECT 'Contributions' AS child_table, c.id AS child_id, c.tenant_id AS child_tenant, 'Members' AS parent_table, p.tenant_id AS parent_tenant
            FROM ""Contributions"" c JOIN ""Members"" p ON p.id = c.member_id WHERE p.tenant_id <> c.tenant_id
            UNION ALL
            SELECT 'Members', c.id, c.tenant_id, 'MemberCategories', p.tenant_id
            FROM ""Members"" c JOIN ""MemberCategories"" p ON p.id = c.member_category_id WHERE p.tenant_id <> c.tenant_id
            UNION ALL
            SELECT 'Receipts', c.id, c.tenant_id, 'ReceiptCategories', p.tenant_id
            FROM ""Receipts"" c JOIN ""ReceiptCategories"" p ON p.id = c.category_id WHERE p.tenant_id <> c.tenant_id
            UNION ALL
            SELECT 'Incomes', c.id, c.tenant_id, 'IncomeCategories', p.tenant_id
            FROM ""Incomes"" c JOIN ""IncomeCategories"" p ON p.id = c.category_id WHERE p.tenant_id <> c.tenant_id
        ) crossing
        ORDER BY child_table, child_id
        LIMIT 50
    LOOP
        problems := problems || format(E'\n  %s %s of tenant %s points to a row of %s that belongs to tenant %s', r.child_table, r.child_id, r.child_tenant, r.parent_table, r.parent_tenant);
    END LOOP;

    IF problems <> '' THEN
        RAISE EXCEPTION 'UV-105: the migration AddCompositeTenantForeignKeys stopped, nothing was changed. These rows point to a parent row of another tenant:%', problems
            USING HINT = 'Move the row to the tenant of its parent or set the reference to null, then start the application again.';
    END IF;
END $$;");
            }

            migrationBuilder.DropForeignKey(
                name: "FK_Contributions_Members_member_id",
                table: "Contributions");

            migrationBuilder.DropForeignKey(
                name: "FK_Incomes_IncomeCategories_category_id",
                table: "Incomes");

            migrationBuilder.DropForeignKey(
                name: "FK_Members_MemberCategories_member_category_id",
                table: "Members");

            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_ReceiptCategories_category_id",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_category_id",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Members_member_category_id",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Incomes_category_id",
                table: "Incomes");

            migrationBuilder.DropIndex(
                name: "IX_Contributions_member_id",
                table: "Contributions");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReceiptCategories_tenant_id_id",
                table: "ReceiptCategories",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Members_tenant_id_id",
                table: "Members",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_MemberCategories_tenant_id_id",
                table: "MemberCategories",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_IncomeCategories_tenant_id_id",
                table: "IncomeCategories",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_tenant_id_category_id",
                table: "Receipts",
                columns: new[] { "tenant_id", "category_id" });

            migrationBuilder.CreateIndex(
                name: "IX_Members_tenant_id_member_category_id",
                table: "Members",
                columns: new[] { "tenant_id", "member_category_id" });

            migrationBuilder.CreateIndex(
                name: "IX_Incomes_tenant_id_category_id",
                table: "Incomes",
                columns: new[] { "tenant_id", "category_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Contributions_Members_tenant_id_member_id",
                table: "Contributions",
                columns: new[] { "tenant_id", "member_id" },
                principalTable: "Members",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Incomes_IncomeCategories_tenant_id_category_id",
                table: "Incomes",
                columns: new[] { "tenant_id", "category_id" },
                principalTable: "IncomeCategories",
                principalColumns: new[] { "tenant_id", "id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Members_MemberCategories_tenant_id_member_category_id",
                table: "Members",
                columns: new[] { "tenant_id", "member_category_id" },
                principalTable: "MemberCategories",
                principalColumns: new[] { "tenant_id", "id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_ReceiptCategories_tenant_id_category_id",
                table: "Receipts",
                columns: new[] { "tenant_id", "category_id" },
                principalTable: "ReceiptCategories",
                principalColumns: new[] { "tenant_id", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Contributions_Members_tenant_id_member_id",
                table: "Contributions");

            migrationBuilder.DropForeignKey(
                name: "FK_Incomes_IncomeCategories_tenant_id_category_id",
                table: "Incomes");

            migrationBuilder.DropForeignKey(
                name: "FK_Members_MemberCategories_tenant_id_member_category_id",
                table: "Members");

            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_ReceiptCategories_tenant_id_category_id",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_tenant_id_category_id",
                table: "Receipts");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReceiptCategories_tenant_id_id",
                table: "ReceiptCategories");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Members_tenant_id_id",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Members_tenant_id_member_category_id",
                table: "Members");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_MemberCategories_tenant_id_id",
                table: "MemberCategories");

            migrationBuilder.DropIndex(
                name: "IX_Incomes_tenant_id_category_id",
                table: "Incomes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_IncomeCategories_tenant_id_id",
                table: "IncomeCategories");

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_category_id",
                table: "Receipts",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_Members_member_category_id",
                table: "Members",
                column: "member_category_id");

            migrationBuilder.CreateIndex(
                name: "IX_Incomes_category_id",
                table: "Incomes",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_Contributions_member_id",
                table: "Contributions",
                column: "member_id");

            migrationBuilder.AddForeignKey(
                name: "FK_Contributions_Members_member_id",
                table: "Contributions",
                column: "member_id",
                principalTable: "Members",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Incomes_IncomeCategories_category_id",
                table: "Incomes",
                column: "category_id",
                principalTable: "IncomeCategories",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "FK_Members_MemberCategories_member_category_id",
                table: "Members",
                column: "member_category_id",
                principalTable: "MemberCategories",
                principalColumn: "id");

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_ReceiptCategories_category_id",
                table: "Receipts",
                column: "category_id",
                principalTable: "ReceiptCategories",
                principalColumn: "id");
        }
    }
}

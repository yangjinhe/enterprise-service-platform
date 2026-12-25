using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseServicePlatform.Migrations
{
    /// <inheritdoc />
    public partial class AddOrgDataScopePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "data_scope",
                table: "sys_roles",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "SELF")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "leader_user_id",
                table: "sys_departments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "path",
                table: "sys_departments",
                type: "varchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "type",
                table: "sys_departments",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "DEPARTMENT")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "owner_dept_id",
                table: "biz_orders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "owner_dept_id",
                table: "biz_opportunities",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "owner_dept_id",
                table: "biz_leads",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "applicant_dept_id",
                table: "biz_documents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "owner_dept_id",
                table: "biz_customers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "owner_id",
                table: "biz_customers",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sys_user_permissions",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    permission_id = table.Column<int>(type: "int", nullable: false),
                    effect = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sys_user_permissions", x => new { x.user_id, x.permission_id });
                    table.ForeignKey(
                        name: "FK_sys_user_permissions_sys_permissions_permission_id",
                        column: x => x.permission_id,
                        principalTable: "sys_permissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_sys_user_permissions_sys_users_user_id",
                        column: x => x.user_id,
                        principalTable: "sys_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_sys_departments_path",
                table: "sys_departments",
                column: "path");

            migrationBuilder.CreateIndex(
                name: "IX_biz_orders_owner_dept_id",
                table: "biz_orders",
                column: "owner_dept_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_owner_dept_id",
                table: "biz_opportunities",
                column: "owner_dept_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_leads_owner_dept_id",
                table: "biz_leads",
                column: "owner_dept_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_documents_applicant_dept_id",
                table: "biz_documents",
                column: "applicant_dept_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_customers_owner_dept_id",
                table: "biz_customers",
                column: "owner_dept_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_customers_owner_id",
                table: "biz_customers",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_sys_user_permissions_permission_id",
                table: "sys_user_permissions",
                column: "permission_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sys_user_permissions");

            migrationBuilder.DropIndex(
                name: "IX_sys_departments_path",
                table: "sys_departments");

            migrationBuilder.DropIndex(
                name: "IX_biz_orders_owner_dept_id",
                table: "biz_orders");

            migrationBuilder.DropIndex(
                name: "IX_biz_opportunities_owner_dept_id",
                table: "biz_opportunities");

            migrationBuilder.DropIndex(
                name: "IX_biz_leads_owner_dept_id",
                table: "biz_leads");

            migrationBuilder.DropIndex(
                name: "IX_biz_documents_applicant_dept_id",
                table: "biz_documents");

            migrationBuilder.DropIndex(
                name: "IX_biz_customers_owner_dept_id",
                table: "biz_customers");

            migrationBuilder.DropIndex(
                name: "IX_biz_customers_owner_id",
                table: "biz_customers");

            migrationBuilder.DropColumn(
                name: "data_scope",
                table: "sys_roles");

            migrationBuilder.DropColumn(
                name: "leader_user_id",
                table: "sys_departments");

            migrationBuilder.DropColumn(
                name: "path",
                table: "sys_departments");

            migrationBuilder.DropColumn(
                name: "type",
                table: "sys_departments");

            migrationBuilder.DropColumn(
                name: "owner_dept_id",
                table: "biz_orders");

            migrationBuilder.DropColumn(
                name: "owner_dept_id",
                table: "biz_opportunities");

            migrationBuilder.DropColumn(
                name: "owner_dept_id",
                table: "biz_leads");

            migrationBuilder.DropColumn(
                name: "applicant_dept_id",
                table: "biz_documents");

            migrationBuilder.DropColumn(
                name: "owner_dept_id",
                table: "biz_customers");

            migrationBuilder.DropColumn(
                name: "owner_id",
                table: "biz_customers");
        }
    }
}

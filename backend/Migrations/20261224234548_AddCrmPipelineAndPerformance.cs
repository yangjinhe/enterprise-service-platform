using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnterpriseServicePlatform.Migrations
{
    /// <inheritdoc />
    public partial class AddCrmPipelineAndPerformance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "opportunity_id",
                table: "biz_orders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "biz_leads",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    lead_no = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    company_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    contact_name = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    contact_phone = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    source = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    estimated_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    owner_id = table.Column<int>(type: "int", nullable: false),
                    status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    remark = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    converted_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_biz_leads", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "perf_monthly_targets",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    month = table.Column<string>(type: "varchar(7)", maxLength: 7, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    lead_target_count = table.Column<int>(type: "int", nullable: false),
                    opportunity_target_count = table.Column<int>(type: "int", nullable: false),
                    order_target_count = table.Column<int>(type: "int", nullable: false),
                    order_target_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    commission_rate = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    bonus_base = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    remark = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_by = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_perf_monthly_targets", x => x.id);
                    table.ForeignKey(
                        name: "FK_perf_monthly_targets_sys_users_user_id",
                        column: x => x.user_id,
                        principalTable: "sys_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "biz_opportunities",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    opp_no = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    title = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    lead_id = table.Column<int>(type: "int", nullable: true),
                    customer_id = table.Column<int>(type: "int", nullable: true),
                    company_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    contact_name = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    contact_phone = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    estimated_amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    stage = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    owner_id = table.Column<int>(type: "int", nullable: false),
                    expected_close_date = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    won_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    order_id = table.Column<int>(type: "int", nullable: true),
                    remark = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_biz_opportunities", x => x.id);
                    table.ForeignKey(
                        name: "FK_biz_opportunities_biz_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "biz_customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_biz_opportunities_biz_leads_lead_id",
                        column: x => x.lead_id,
                        principalTable: "biz_leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_biz_orders_opportunity_id",
                table: "biz_orders",
                column: "opportunity_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_leads_created_at",
                table: "biz_leads",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_biz_leads_lead_no",
                table: "biz_leads",
                column: "lead_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_biz_leads_owner_id",
                table: "biz_leads",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_created_at",
                table: "biz_opportunities",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_customer_id",
                table: "biz_opportunities",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_lead_id",
                table: "biz_opportunities",
                column: "lead_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_opp_no",
                table: "biz_opportunities",
                column: "opp_no",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_order_id",
                table: "biz_opportunities",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_biz_opportunities_owner_id",
                table: "biz_opportunities",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "IX_perf_monthly_targets_month_user_id",
                table: "perf_monthly_targets",
                columns: new[] { "month", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_perf_monthly_targets_user_id",
                table: "perf_monthly_targets",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_biz_orders_biz_opportunities_opportunity_id",
                table: "biz_orders",
                column: "opportunity_id",
                principalTable: "biz_opportunities",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_biz_orders_biz_opportunities_opportunity_id",
                table: "biz_orders");

            migrationBuilder.DropTable(
                name: "biz_opportunities");

            migrationBuilder.DropTable(
                name: "perf_monthly_targets");

            migrationBuilder.DropTable(
                name: "biz_leads");

            migrationBuilder.DropIndex(
                name: "IX_biz_orders_opportunity_id",
                table: "biz_orders");

            migrationBuilder.DropColumn(
                name: "opportunity_id",
                table: "biz_orders");
        }
    }
}

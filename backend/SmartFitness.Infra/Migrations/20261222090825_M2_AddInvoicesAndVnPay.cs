using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M2_AddInvoicesAndVnPay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invoices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    membership_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pt_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assigned_pt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    seller_pt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    promotion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    original_amount_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    discount_amount_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    final_amount_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    payment_method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    vnp_txn_ref = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vnp_transaction_no = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    vnp_response_code = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    staff_id = table.Column<Guid>(type: "uuid", nullable: true),
                    query_dr_attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_query_dr_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoices", x => x.id);
                    table.CheckConstraint("ck_invoices_discount_amount_non_negative", "discount_amount_vnd >= 0");
                    table.CheckConstraint("ck_invoices_final_amount_non_negative", "final_amount_vnd >= 0");
                    table.CheckConstraint("ck_invoices_original_amount_non_negative", "original_amount_vnd >= 0");
                    table.CheckConstraint("ck_invoices_query_dr_attempts_non_negative", "query_dr_attempts >= 0");
                    table.ForeignKey(
                        name: "FK_invoices_membership_plans_membership_plan_id",
                        column: x => x.membership_plan_id,
                        principalTable: "membership_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_promotions_promotion_id",
                        column: x => x.promotion_id,
                        principalTable: "promotions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_pt_packages_pt_package_id",
                        column: x => x.pt_package_id,
                        principalTable: "pt_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_member_id_created_at",
                table: "invoices",
                columns: new[] { "member_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_invoices_membership_plan_id",
                table: "invoices",
                column: "membership_plan_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_promotion_id",
                table: "invoices",
                column: "promotion_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_pt_package_id",
                table: "invoices",
                column: "pt_package_id");

            migrationBuilder.CreateIndex(
                name: "ix_invoices_status_expires_at",
                table: "invoices",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_invoices_vnp_txn_ref",
                table: "invoices",
                column: "vnp_txn_ref",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoices");
        }
    }
}

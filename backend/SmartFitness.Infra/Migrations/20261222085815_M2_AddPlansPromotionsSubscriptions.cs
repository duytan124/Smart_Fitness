using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M2_AddPlansPromotionsSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "membership_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    duration_days = table.Column<int>(type: "integer", nullable: false),
                    duration_months = table.Column<int>(type: "integer", nullable: false),
                    price_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    is_discontinued = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    discontinued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_membership_plans", x => x.id);
                    table.CheckConstraint("ck_membership_plans_duration_days_positive", "duration_days > 0");
                    table.CheckConstraint("ck_membership_plans_duration_months_non_negative", "duration_months >= 0");
                    table.CheckConstraint("ck_membership_plans_price_non_negative", "price_vnd >= 0");
                });

            migrationBuilder.CreateTable(
                name: "promotions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    discount_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    discount_value = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    max_uses = table.Column<int>(type: "integer", nullable: true),
                    used_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_promotions", x => x.id);
                    table.CheckConstraint("ck_promotions_discount_value_positive", "discount_value > 0");
                    table.CheckConstraint("ck_promotions_max_uses_positive", "max_uses IS NULL OR max_uses > 0");
                    table.CheckConstraint("ck_promotions_used_count_non_negative", "used_count >= 0");
                    table.CheckConstraint("ck_promotions_valid_window", "valid_to > valid_from");
                });

            migrationBuilder.CreateTable(
                name: "pt_packages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    total_sessions = table.Column<int>(type: "integer", nullable: false),
                    validity_days = table.Column<int>(type: "integer", nullable: false),
                    price_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    commission_percent_override = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    is_discontinued = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    discontinued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pt_packages", x => x.id);
                    table.CheckConstraint("ck_pt_packages_commission_override_range", "commission_percent_override IS NULL OR (commission_percent_override >= 0 AND commission_percent_override <= 30)");
                    table.CheckConstraint("ck_pt_packages_price_non_negative", "price_vnd >= 0");
                    table.CheckConstraint("ck_pt_packages_total_sessions_positive", "total_sessions > 0");
                    table.CheckConstraint("ck_pt_packages_validity_days_positive", "validity_days > 0");
                });

            migrationBuilder.CreateTable(
                name: "subscriptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    membership_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pt_package_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    total_sessions = table.Column<int>(type: "integer", nullable: true),
                    used_sessions = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    held_sessions = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    assigned_pt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    seller_pt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    commission_rate_snapshot = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    freeze_used = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    frozen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    duration_months_snapshot = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscriptions", x => x.id);
                    table.CheckConstraint("ck_subscriptions_commission_rate_range", "commission_rate_snapshot >= 0 AND commission_rate_snapshot <= 30");
                    table.CheckConstraint("ck_subscriptions_duration_months_non_negative", "duration_months_snapshot >= 0");
                    table.CheckConstraint("ck_subscriptions_end_after_start", "end_at > start_at");
                    table.CheckConstraint("ck_subscriptions_held_sessions_non_negative", "held_sessions >= 0");
                    table.CheckConstraint("ck_subscriptions_used_sessions_non_negative", "used_sessions >= 0");
                    table.ForeignKey(
                        name: "FK_subscriptions_membership_plans_membership_plan_id",
                        column: x => x.membership_plan_id,
                        principalTable: "membership_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_subscriptions_pt_packages_pt_package_id",
                        column: x => x.pt_package_id,
                        principalTable: "pt_packages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_subscriptions_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_membership_plans_is_discontinued",
                table: "membership_plans",
                column: "is_discontinued");

            migrationBuilder.CreateIndex(
                name: "ix_promotions_code",
                table: "promotions",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pt_packages_is_discontinued",
                table: "pt_packages",
                column: "is_discontinued");

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_assigned_pt_id",
                table: "subscriptions",
                column: "assigned_pt_id");

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_end_at",
                table: "subscriptions",
                column: "end_at");

            migrationBuilder.CreateIndex(
                name: "ix_subscriptions_member_id_kind_status",
                table: "subscriptions",
                columns: new[] { "member_id", "kind", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_subscriptions_membership_plan_id",
                table: "subscriptions",
                column: "membership_plan_id");

            migrationBuilder.CreateIndex(
                name: "IX_subscriptions_pt_package_id",
                table: "subscriptions",
                column: "pt_package_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "promotions");

            migrationBuilder.DropTable(
                name: "subscriptions");

            migrationBuilder.DropTable(
                name: "membership_plans");

            migrationBuilder.DropTable(
                name: "pt_packages");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M4_AddPayrollAndViolations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payroll_periods",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year_month = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    base_salary_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    payable_sessions_count = table.Column<int>(type: "integer", nullable: false),
                    session_pay_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    commission_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    adjustment_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    total_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    locked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    locked_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payroll_periods", x => x.id);
                    table.CheckConstraint("ck_payroll_periods_base_salary_non_negative", "base_salary_vnd >= 0");
                    table.CheckConstraint("ck_payroll_periods_commission_non_negative", "commission_vnd >= 0");
                    table.CheckConstraint("ck_payroll_periods_payable_sessions_non_negative", "payable_sessions_count >= 0");
                    table.CheckConstraint("ck_payroll_periods_session_pay_non_negative", "session_pay_vnd >= 0");
                    table.ForeignKey(
                        name: "FK_payroll_periods_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pt_violation_ledger",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    violation_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    points = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    explanation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    explanation_submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    explanation_deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    waived_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    waive_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    waived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pt_violation_ledger", x => x.id);
                    table.CheckConstraint("ck_pt_violation_ledger_points_positive", "points > 0");
                    table.ForeignKey(
                        name: "FK_pt_violation_ledger_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pt_violation_ledger_users_waived_by_user_id",
                        column: x => x.waived_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "payroll_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    payroll_period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true),
                    amount_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payroll_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_payroll_lines_payroll_periods_payroll_period_id",
                        column: x => x.payroll_period_id,
                        principalTable: "payroll_periods",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_payroll_lines_payroll_period_id",
                table: "payroll_lines",
                column: "payroll_period_id");

            migrationBuilder.CreateIndex(
                name: "ix_payroll_periods_pt_id_year_month",
                table: "payroll_periods",
                columns: new[] { "pt_id", "year_month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pt_violation_ledger_pt_id_created_at",
                table: "pt_violation_ledger",
                columns: new[] { "pt_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_pt_violation_ledger_waived_by_user_id",
                table: "pt_violation_ledger",
                column: "waived_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payroll_lines");

            migrationBuilder.DropTable(
                name: "pt_violation_ledger");

            migrationBuilder.DropTable(
                name: "payroll_periods");
        }
    }
}

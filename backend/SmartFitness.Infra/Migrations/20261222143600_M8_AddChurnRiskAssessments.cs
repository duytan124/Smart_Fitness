using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M8_AddChurnRiskAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "churn_risk_assessments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assessment_date = table.Column<DateOnly>(type: "date", nullable: false),
                    mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    risk_score = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    risk_level = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    days_since_last_activity = table.Column<int>(type: "integer", nullable: false),
                    top_reasons_json = table.Column<string>(type: "jsonb", nullable: false),
                    admin_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    admin_approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_churn_risk_assessments", x => x.id);
                    table.CheckConstraint("ck_churn_risk_assessments_days_non_negative", "days_since_last_activity >= 0");
                    table.CheckConstraint("ck_churn_risk_assessments_score_range", "risk_score >= 0 AND risk_score <= 100");
                    table.ForeignKey(
                        name: "FK_churn_risk_assessments_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_churn_risk_assessments_assessment_date_risk_level",
                table: "churn_risk_assessments",
                columns: new[] { "assessment_date", "risk_level" });

            migrationBuilder.CreateIndex(
                name: "ux_churn_risk_assessments_member_id_assessment_date",
                table: "churn_risk_assessments",
                columns: new[] { "member_id", "assessment_date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "churn_risk_assessments");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M6_AddWorkoutPlansAndExtractUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_extract_usage",
                columns: table => new
                {
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usage_date = table.Column<DateOnly>(type: "date", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_extract_usage", x => new { x.pt_id, x.usage_date });
                    table.CheckConstraint("ck_ai_extract_usage_count_non_negative", "count >= 0");
                    table.ForeignKey(
                        name: "FK_ai_extract_usage_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "workout_plans",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reviewed_by_pt = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workout_plans", x => x.id);
                    table.ForeignKey(
                        name: "FK_workout_plans_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workout_plans_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workout_plan_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day_index = table.Column<int>(type: "integer", nullable: false),
                    order_index = table.Column<int>(type: "integer", nullable: false),
                    exercise_id = table.Column<Guid>(type: "uuid", nullable: true),
                    display_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    sets = table.Column<int>(type: "integer", nullable: false),
                    reps = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    rest_seconds = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workout_plan_items", x => x.id);
                    table.CheckConstraint("ck_workout_plan_items_day_index_positive", "day_index >= 1");
                    table.CheckConstraint("ck_workout_plan_items_order_index_positive", "order_index >= 1");
                    table.CheckConstraint("ck_workout_plan_items_rest_non_negative", "rest_seconds >= 0");
                    table.CheckConstraint("ck_workout_plan_items_sets_positive", "sets >= 1");
                    table.ForeignKey(
                        name: "FK_workout_plan_items_exercises_exercise_id",
                        column: x => x.exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_workout_plan_items_workout_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "workout_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_workout_plan_items_exercise_id",
                table: "workout_plan_items",
                column: "exercise_id");

            migrationBuilder.CreateIndex(
                name: "ix_workout_plan_items_plan_day_order",
                table: "workout_plan_items",
                columns: new[] { "plan_id", "day_index", "order_index" });

            migrationBuilder.CreateIndex(
                name: "ix_workout_plans_member_id_is_active",
                table: "workout_plans",
                columns: new[] { "member_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_workout_plans_pt_id_created_at",
                table: "workout_plans",
                columns: new[] { "pt_id", "created_at" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_extract_usage");

            migrationBuilder.DropTable(
                name: "workout_plan_items");

            migrationBuilder.DropTable(
                name: "workout_plans");
        }
    }
}

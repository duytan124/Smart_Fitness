using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M6_AddDailyPlanCompletionToWorkoutSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_daily_plan_completed",
                table: "workout_sessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "planned_exercise_count",
                table: "workout_sessions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "planned_exercises_json",
                table: "workout_sessions",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_daily_plan_completed",
                table: "workout_sessions");

            migrationBuilder.DropColumn(
                name: "planned_exercise_count",
                table: "workout_sessions");

            migrationBuilder.DropColumn(
                name: "planned_exercises_json",
                table: "workout_sessions");
        }
    }
}

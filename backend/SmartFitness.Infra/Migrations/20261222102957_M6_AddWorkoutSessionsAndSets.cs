using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M6_AddWorkoutSessionsAndSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "workout_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    vietnam_date = table.Column<DateOnly>(type: "date", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workout_sessions", x => x.id);
                    table.ForeignKey(
                        name: "FK_workout_sessions_pt_bookings_booking_id",
                        column: x => x.booking_id,
                        principalTable: "pt_bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_workout_sessions_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workout_sessions_workout_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "workout_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "workout_sets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    exercise_id = table.Column<Guid>(type: "uuid", nullable: false),
                    substituted_from_exercise_id = table.Column<Guid>(type: "uuid", nullable: true),
                    set_no = table.Column<int>(type: "integer", nullable: false),
                    reps = table.Column<int>(type: "integer", nullable: false),
                    weight_kg = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    rpe = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workout_sets", x => x.id);
                    table.CheckConstraint("ck_workout_sets_reps_positive", "reps > 0");
                    table.CheckConstraint("ck_workout_sets_rpe_range", "rpe IS NULL OR (rpe >= 1 AND rpe <= 10)");
                    table.CheckConstraint("ck_workout_sets_set_no_positive", "set_no > 0");
                    table.CheckConstraint("ck_workout_sets_weight_kg_non_negative", "weight_kg >= 0");
                    table.ForeignKey(
                        name: "FK_workout_sets_exercises_exercise_id",
                        column: x => x.exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workout_sets_exercises_substituted_from_exercise_id",
                        column: x => x.substituted_from_exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_workout_sets_workout_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "workout_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_workout_sessions_booking_id",
                table: "workout_sessions",
                column: "booking_id");

            migrationBuilder.CreateIndex(
                name: "ix_workout_sessions_member_id_started_at",
                table: "workout_sessions",
                columns: new[] { "member_id", "started_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_workout_sessions_member_id_vietnam_date",
                table: "workout_sessions",
                columns: new[] { "member_id", "vietnam_date" });

            migrationBuilder.CreateIndex(
                name: "IX_workout_sessions_plan_id",
                table: "workout_sessions",
                column: "plan_id");

            migrationBuilder.CreateIndex(
                name: "ix_workout_sets_client_uuid",
                table: "workout_sets",
                column: "client_uuid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_workout_sets_exercise_id",
                table: "workout_sets",
                column: "exercise_id");

            migrationBuilder.CreateIndex(
                name: "ix_workout_sets_session_exercise_set_no",
                table: "workout_sets",
                columns: new[] { "session_id", "exercise_id", "set_no" });

            migrationBuilder.CreateIndex(
                name: "IX_workout_sets_substituted_from_exercise_id",
                table: "workout_sets",
                column: "substituted_from_exercise_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "workout_sets");

            migrationBuilder.DropTable(
                name: "workout_sessions");
        }
    }
}

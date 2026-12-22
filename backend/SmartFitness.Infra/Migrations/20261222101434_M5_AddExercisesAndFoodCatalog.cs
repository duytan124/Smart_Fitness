using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M5_AddExercisesAndFoodCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "exercises",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    equipment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    primary_muscle = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    secondary_muscles_json = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "[]"),
                    difficulty = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    setup_guide = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    video_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    thumbnail_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_exercises", x => x.id);
                    table.CheckConstraint("ck_exercises_difficulty_valid", "difficulty IN ('Beginner', 'Intermediate', 'Advanced')");
                    table.CheckConstraint("ck_exercises_primary_muscle_valid", "primary_muscle IN ('Chest', 'Back', 'Legs', 'Shoulders', 'Arms', 'Core', 'Cardio', 'FullBody')");
                    table.ForeignKey(
                        name: "FK_exercises_gym_equipment_equipment_id",
                        column: x => x.equipment_id,
                        principalTable: "gym_equipment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "food_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    serving_unit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    calories = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    protein_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    carb_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    fat_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    meal_tags_json = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "[]"),
                    is_snack_allowed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_food_items", x => x.id);
                    table.CheckConstraint("ck_food_items_macros_non_negative", "calories >= 0 AND protein_g >= 0 AND carb_g >= 0 AND fat_g >= 0");
                });

            migrationBuilder.CreateTable(
                name: "exercise_contraindications",
                columns: table => new
                {
                    exercise_id = table.Column<Guid>(type: "uuid", nullable: false),
                    injury_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_exercise_contraindications", x => new { x.exercise_id, x.injury_code });
                    table.ForeignKey(
                        name: "FK_exercise_contraindications_exercises_exercise_id",
                        column: x => x.exercise_id,
                        principalTable: "exercises",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_exercises_code",
                table: "exercises",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exercises_equipment_id",
                table: "exercises",
                column: "equipment_id");

            migrationBuilder.CreateIndex(
                name: "ix_exercises_primary_muscle",
                table: "exercises",
                column: "primary_muscle");

            migrationBuilder.CreateIndex(
                name: "ix_food_items_code",
                table: "food_items",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_food_items_is_snack_allowed",
                table: "food_items",
                column: "is_snack_allowed");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "exercise_contraindications");

            migrationBuilder.DropTable(
                name: "food_items");

            migrationBuilder.DropTable(
                name: "exercises");
        }
    }
}

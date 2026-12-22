using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M7_AddNutritionTargetsAndIntake : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "daily_intake_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    log_date = table.Column<DateOnly>(type: "date", nullable: false),
                    meal_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    food_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    servings = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    kcal = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    protein_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    carb_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    fat_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: false),
                    logged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_intake_logs", x => x.id);
                    table.CheckConstraint("ck_daily_intake_logs_macros_non_negative", "kcal >= 0 AND protein_g >= 0 AND carb_g >= 0 AND fat_g >= 0");
                    table.CheckConstraint("ck_daily_intake_logs_servings_range", "servings > 0 AND servings <= 20");
                    table.ForeignKey(
                        name: "FK_daily_intake_logs_food_items_food_item_id",
                        column: x => x.food_item_id,
                        principalTable: "food_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_daily_intake_logs_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "daily_nutrition_targets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_date = table.Column<DateOnly>(type: "date", nullable: false),
                    is_training_day = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_under_18 = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    pal = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    goal_snapshot = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    target_kcal = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    protein_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: true),
                    carb_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: true),
                    fat_g = table.Column<decimal>(type: "numeric(7,2)", precision: 7, scale: 2, nullable: true),
                    water_ml = table.Column<int>(type: "integer", nullable: false),
                    bmi_adjusted_clamp_applied = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    formula_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    sources_json = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "[]"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_nutrition_targets", x => x.id);
                    table.CheckConstraint("ck_daily_nutrition_targets_pal_positive", "pal > 0");
                    table.CheckConstraint("ck_daily_nutrition_targets_water_positive", "water_ml > 0");
                    table.ForeignKey(
                        name: "FK_daily_nutrition_targets_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_daily_intake_logs_food_item_id",
                table: "daily_intake_logs",
                column: "food_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_daily_intake_logs_member_id_log_date",
                table: "daily_intake_logs",
                columns: new[] { "member_id", "log_date" });

            migrationBuilder.CreateIndex(
                name: "ix_daily_nutrition_targets_member_id_target_date",
                table: "daily_nutrition_targets",
                columns: new[] { "member_id", "target_date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_intake_logs");

            migrationBuilder.DropTable(
                name: "daily_nutrition_targets");
        }
    }
}

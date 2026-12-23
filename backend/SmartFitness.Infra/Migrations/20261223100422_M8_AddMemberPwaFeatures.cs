using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M8_AddMemberPwaFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "daily_water_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    log_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount_ml = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_water_logs", x => x.id);
                    table.CheckConstraint("ck_daily_water_logs_amount_ml", "amount_ml >= 50 AND amount_ml <= 2000");
                    table.ForeignKey(
                        name: "FK_daily_water_logs_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "member_pwa_preferences",
                columns: table => new
                {
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    water_reminder_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    water_reminder_interval_minutes = table.Column<int>(type: "integer", nullable: false),
                    water_reminder_start_hour = table.Column<int>(type: "integer", nullable: false),
                    water_reminder_end_hour = table.Column<int>(type: "integer", nullable: false),
                    last_water_reminder_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    strava_connected = table.Column<bool>(type: "boolean", nullable: false),
                    strava_athlete_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    strava_athlete_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    strava_access_token = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    strava_refresh_token = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    strava_token_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    strava_connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    strava_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_member_pwa_preferences", x => x.member_id);
                    table.CheckConstraint("ck_member_pwa_preferences_water_interval", "water_reminder_interval_minutes >= 30 AND water_reminder_interval_minutes <= 360");
                    table.ForeignKey(
                        name: "FK_member_pwa_preferences_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_daily_water_logs_member_id_log_date",
                table: "daily_water_logs",
                columns: new[] { "member_id", "log_date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_water_logs");

            migrationBuilder.DropTable(
                name: "member_pwa_preferences");
        }
    }
}

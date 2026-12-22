using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M7_AddAiRoadmapAndKeyPool : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_api_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    key_ciphertext = table.Column<string>(type: "text", nullable: false),
                    key_iv = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    key_hint = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    cooldown_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failure_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_api_keys", x => x.id);
                    table.CheckConstraint("ck_ai_api_keys_failure_count_non_negative", "failure_count >= 0");
                });

            migrationBuilder.CreateTable(
                name: "ai_roadmap_usage",
                columns: table => new
                {
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usage_date = table.Column<DateOnly>(type: "date", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_roadmap_usage", x => new { x.member_id, x.usage_date });
                    table.CheckConstraint("ck_ai_roadmap_usage_count_non_negative", "count >= 0");
                    table.ForeignKey(
                        name: "FK_ai_roadmap_usage_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ai_roadmaps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generated_source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_under_18 = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    days_per_week = table.Column<int>(type: "integer", nullable: false, defaultValue: 3),
                    payload_json = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "{}"),
                    disclaimer_vi = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ai_disclosure_vi = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    escalation_hint_vi = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    dropped_unsafe_exercise_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_roadmaps", x => x.id);
                    table.CheckConstraint("ck_ai_roadmaps_days_range", "days_per_week >= 3 AND days_per_week <= 5");
                    table.CheckConstraint("ck_ai_roadmaps_dropped_count_non_negative", "dropped_unsafe_exercise_count >= 0");
                    table.ForeignKey(
                        name: "FK_ai_roadmaps_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ai_api_keys_provider_status_last_used_at",
                table: "ai_api_keys",
                columns: new[] { "provider", "status", "last_used_at" });

            migrationBuilder.CreateIndex(
                name: "ix_ai_roadmaps_member_id_created_at",
                table: "ai_roadmaps",
                columns: new[] { "member_id", "created_at" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_api_keys");

            migrationBuilder.DropTable(
                name: "ai_roadmap_usage");

            migrationBuilder.DropTable(
                name: "ai_roadmaps");
        }
    }
}

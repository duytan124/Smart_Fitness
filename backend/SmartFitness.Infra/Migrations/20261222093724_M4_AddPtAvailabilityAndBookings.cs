using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M4_AddPtAvailabilityAndBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pt_blocked_slots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pt_blocked_slots", x => x.id);
                    table.CheckConstraint("ck_pt_blocked_slots_end_after_start", "end_at > start_at");
                    table.ForeignKey(
                        name: "FK_pt_blocked_slots_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pt_bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    session_rate_snapshot_vnd = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    hold_session_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    cancel_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pt_completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    member_confirm_deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dispute_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    dispute_deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    admin_resolution_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pt_bookings", x => x.id);
                    table.CheckConstraint("ck_pt_bookings_end_after_start", "end_at > start_at");
                    table.CheckConstraint("ck_pt_bookings_session_rate_non_negative", "session_rate_snapshot_vnd >= 0");
                    table.ForeignKey(
                        name: "FK_pt_bookings_subscriptions_subscription_id",
                        column: x => x.subscription_id,
                        principalTable: "subscriptions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pt_bookings_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pt_bookings_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pt_weekly_availabilities",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day_of_week = table.Column<int>(type: "integer", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pt_weekly_availabilities", x => x.id);
                    table.CheckConstraint("ck_pt_weekly_availabilities_day_of_week", "day_of_week >= 0 AND day_of_week <= 6");
                    table.CheckConstraint("ck_pt_weekly_availabilities_end_after_start", "end_time > start_time");
                    table.ForeignKey(
                        name: "FK_pt_weekly_availabilities_users_pt_id",
                        column: x => x.pt_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "booking_status_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    to_status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_status_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_booking_status_history_pt_bookings_booking_id",
                        column: x => x.booking_id,
                        principalTable: "pt_bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_booking_status_history_booking_id_created_at",
                table: "booking_status_history",
                columns: new[] { "booking_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pt_blocked_slots_pt_id_start_at",
                table: "pt_blocked_slots",
                columns: new[] { "pt_id", "start_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pt_bookings_member_id_start_at",
                table: "pt_bookings",
                columns: new[] { "member_id", "start_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pt_bookings_pt_id_start_at",
                table: "pt_bookings",
                columns: new[] { "pt_id", "start_at" });

            migrationBuilder.CreateIndex(
                name: "ix_pt_bookings_status_start_at",
                table: "pt_bookings",
                columns: new[] { "status", "start_at" });

            migrationBuilder.CreateIndex(
                name: "IX_pt_bookings_subscription_id",
                table: "pt_bookings",
                column: "subscription_id");

            migrationBuilder.CreateIndex(
                name: "ix_pt_weekly_availabilities_pt_id_day_of_week",
                table: "pt_weekly_availabilities",
                columns: new[] { "pt_id", "day_of_week" });

            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            migrationBuilder.Sql("""
                ALTER TABLE pt_bookings
                ADD CONSTRAINT ex_pt_bookings_no_overlap
                EXCLUDE USING gist (
                    pt_id WITH =,
                    tstzrange(start_at, end_at, '[)') WITH &&
                )
                WHERE (status IN ('Pending', 'Approved'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE pt_bookings DROP CONSTRAINT IF EXISTS ex_pt_bookings_no_overlap;");

            migrationBuilder.DropTable(
                name: "booking_status_history");

            migrationBuilder.DropTable(
                name: "pt_blocked_slots");

            migrationBuilder.DropTable(
                name: "pt_weekly_availabilities");

            migrationBuilder.DropTable(
                name: "pt_bookings");
        }
    }
}

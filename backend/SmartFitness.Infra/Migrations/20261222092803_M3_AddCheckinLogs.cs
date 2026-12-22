using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M3_AddCheckinLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "checkin_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    staff_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reject_reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_first_checkin_today = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    vietnam_date = table.Column<DateOnly>(type: "date", nullable: false),
                    checked_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checkin_logs", x => x.id);
                    table.ForeignKey(
                        name: "FK_checkin_logs_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_checkin_logs_users_staff_id",
                        column: x => x.staff_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_checkin_logs_checked_in_at",
                table: "checkin_logs",
                column: "checked_in_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_checkin_logs_member_id_checked_in_at",
                table: "checkin_logs",
                columns: new[] { "member_id", "checked_in_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_checkin_logs_member_id_vietnam_date",
                table: "checkin_logs",
                columns: new[] { "member_id", "vietnam_date" });

            migrationBuilder.CreateIndex(
                name: "IX_checkin_logs_staff_id",
                table: "checkin_logs",
                column: "staff_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checkin_logs");
        }
    }
}

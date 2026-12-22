using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M5_AddGymEquipment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gym_equipment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gym_equipment", x => x.id);
                    table.CheckConstraint("ck_gym_equipment_status_valid", "status IN ('Available', 'Maintenance', 'Broken', 'Decommissioned')");
                });

            migrationBuilder.CreateTable(
                name: "equipment_maintenance_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    equipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status_before = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    status_after = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_maintenance_logs", x => x.id);
                    table.CheckConstraint("ck_equipment_maintenance_logs_status_after_valid", "status_after IN ('Available', 'Maintenance', 'Broken', 'Decommissioned')");
                    table.CheckConstraint("ck_equipment_maintenance_logs_status_before_valid", "status_before IN ('Available', 'Maintenance', 'Broken', 'Decommissioned')");
                    table.ForeignKey(
                        name: "FK_equipment_maintenance_logs_gym_equipment_equipment_id",
                        column: x => x.equipment_id,
                        principalTable: "gym_equipment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_equipment_maintenance_logs_equipment_id_created_at",
                table: "equipment_maintenance_logs",
                columns: new[] { "equipment_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "ix_gym_equipment_code",
                table: "gym_equipment",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gym_equipment_status",
                table: "gym_equipment",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_gym_equipment_zone",
                table: "gym_equipment",
                column: "zone");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "equipment_maintenance_logs");

            migrationBuilder.DropTable(
                name: "gym_equipment");
        }
    }
}

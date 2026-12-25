using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M2_AddMemberVouchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "member_vouchers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    promotion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    is_used = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_member_vouchers", x => x.id);
                    table.CheckConstraint("ck_member_vouchers_used_consistency", "used_at IS NULL OR is_used = true");
                    table.ForeignKey(
                        name: "FK_member_vouchers_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_member_vouchers_promotions_promotion_id",
                        column: x => x.promotion_id,
                        principalTable: "promotions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_member_vouchers_users_member_id",
                        column: x => x.member_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_member_vouchers_invoice_id",
                table: "member_vouchers",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "ix_member_vouchers_member_status",
                table: "member_vouchers",
                columns: new[] { "member_id", "is_used", "received_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ux_member_vouchers_promotion_member",
                table: "member_vouchers",
                columns: new[] { "promotion_id", "member_id" },
                unique: true);

            migrationBuilder.Sql(@"
                UPDATE promotions SET max_uses = NULL;

                INSERT INTO member_vouchers (id, promotion_id, member_id, received_at, is_used, used_at, invoice_id)
                SELECT
                    gen_random_uuid(),
                    p.id,
                    u.id,
                    NOW(),
                    CASE WHEN paid_inv.id IS NOT NULL THEN TRUE ELSE FALSE END,
                    paid_inv.paid_at,
                    paid_inv.id
                FROM promotions p
                CROSS JOIN users u
                LEFT JOIN LATERAL (
                    SELECT i.id, COALESCE(i.paid_at, i.created_at) AS paid_at
                    FROM invoices i
                    WHERE i.promotion_id = p.id
                      AND i.member_id = u.id
                      AND i.status = 'Paid'
                    ORDER BY i.created_at DESC
                    LIMIT 1
                ) paid_inv ON TRUE
                WHERE u.role = 'Member'
                  AND ((p.is_active = TRUE AND p.valid_to > NOW()) OR paid_inv.id IS NOT NULL)
                ON CONFLICT (promotion_id, member_id) DO NOTHING;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "member_vouchers");
        }
    }
}

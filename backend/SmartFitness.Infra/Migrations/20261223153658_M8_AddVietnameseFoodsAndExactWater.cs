using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartFitness.Infra.Migrations
{
    /// <inheritdoc />
    public partial class M8_AddVietnameseFoodsAndExactWater : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_daily_water_logs_amount_ml",
                table: "daily_water_logs");

            migrationBuilder.AddColumn<string>(
                name: "image_url",
                table: "food_items",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_daily_water_logs_amount_ml",
                table: "daily_water_logs",
                sql: "amount_ml >= 10 AND amount_ml <= 2000");

            migrationBuilder.Sql("""
                UPDATE food_items AS f
                SET name = v.name,
                    serving_unit = v.serving_unit,
                    calories = v.calories,
                    protein_g = v.protein_g,
                    carb_g = v.carb_g,
                    fat_g = v.fat_g,
                    meal_tags_json = v.meal_tags_json::jsonb,
                    is_snack_allowed = v.is_snack_allowed,
                    image_url = COALESCE(NULLIF(f.image_url, ''), '/images/foods/' || LOWER(v.code) || '.jpg')
                FROM (VALUES
                    ('FOOD-PHO-BO-TAI', 'Phở bò tái nạm nước trong', '1 tô vừa (500ml)', 430.00, 26.00, 56.00, 10.50, '["breakfast","lunch"]', false),
                    ('FOOD-BANH-MI-TRUNG', 'Bánh mì trứng ốp la dưa leo', '1 ổ vừa', 340.00, 15.00, 42.00, 11.50, '["breakfast"]', false),
                    ('FOOD-BUN-GA-NUONG', 'Bún thịt gà nướng sả rau sống', '1 tô (380g)', 415.00, 30.00, 50.00, 9.50, '["breakfast","lunch"]', false),
                    ('FOOD-CHAO-YEN-MACH-GA', 'Cháo gà xé hành ngò', '1 tô (350ml)', 295.00, 25.00, 34.00, 6.00, '["breakfast","dinner"]', false),
                    ('FOOD-YEN-MACH', 'Xôi đỗ xanh ruốc gà', '1 gói nhỏ (160g)', 330.00, 13.00, 54.00, 6.50, '["breakfast"]', false),
                    ('FOOD-TRUNG-GA-LUOC', 'Trứng gà ta luộc chấm muối tiêu chanh', '2 quả (100g)', 155.00, 12.60, 1.20, 10.60, '["breakfast","snack"]', true),
                    ('FOOD-COM-TRANG', 'Cơm tấm sườn nướng nạc bì đồ chua', '1 dĩa vừa', 560.00, 34.00, 68.00, 15.50, '["lunch"]', false),
                    ('FOOD-COM-GAO-LUT', 'Cơm gạo lứt ức gà áp chảo bông cải', '1 phần (350g)', 420.00, 36.00, 48.00, 8.50, '["lunch","dinner"]', false),
                    ('FOOD-UC-GA-LUOC', 'Ức gà ta luộc lá chanh', '1 dĩa (150g)', 245.00, 45.00, 0.00, 5.40, '["lunch","dinner"]', false),
                    ('FOOD-BO-XAO-BONG-CAI', 'Thịt bò xào bông cải xanh tỏi', '1 dĩa (220g)', 265.00, 27.00, 11.00, 12.00, '["lunch","dinner"]', false),
                    ('FOOD-CA-BASA-NUONG', 'Cá basa kho tộ ít đường kèm cơm trắng', '1 phần (320g)', 465.00, 29.00, 52.00, 14.00, '["lunch","dinner"]', false),
                    ('FOOD-CA-HOI-AP-CHAO', 'Cá diêu hồng hấp gừng hành rau luộc', '1 phần (250g)', 260.00, 32.00, 6.00, 11.00, '["lunch","dinner"]', false),
                    ('FOOD-TOM-HAP', 'Tôm sú hấp sả gừng', '1 dĩa (150g)', 150.00, 34.00, 1.00, 1.20, '["lunch","dinner"]', false),
                    ('FOOD-DAU-HU-NON', 'Đậu hũ sốt cà chua thịt băm', '1 dĩa (220g)', 235.00, 18.00, 10.00, 13.50, '["lunch","dinner"]', false),
                    ('FOOD-RAU-CU-LUOC', 'Canh cải xanh thịt bằm & rau củ luộc', '1 tô + đĩa nhỏ', 135.00, 11.00, 14.00, 3.80, '["lunch","dinner"]', false),
                    ('FOOD-WHEY-PROTEIN', 'Bún bò Huế nạc bắp bò ít mỡ', '1 tô vừa', 475.00, 31.00, 58.00, 12.50, '["breakfast","lunch","dinner"]', false),
                    ('FOOD-KHOAI-LANG-LUOC', 'Khoai lang mật luộc', '1 củ vừa (160g)', 140.00, 2.50, 32.00, 0.30, '["breakfast","snack"]', true),
                    ('FOOD-CHUOI-CHIN', 'Chuối tiêu chín Việt Nam', '2 quả vừa (200g)', 175.00, 2.20, 44.00, 0.60, '["breakfast","snack"]', true),
                    ('FOOD-SUA-DAU-NANH', 'Sữa đậu nành tươi lá dứa ít đường', '1 ly (250ml)', 105.00, 8.50, 9.00, 3.80, '["breakfast","snack"]', true),
                    ('FOOD-SUA-CHUA-HY-LAP', 'Sữa chua ít đường hạt chia dâu tươi', '1 hũ (120g)', 125.00, 7.50, 14.00, 4.20, '["snack"]', true),
                    ('FOOD-BO-MIENG-TUOI', 'Bơ sáp Đắk Lắk cắt lát', '1/2 quả (100g)', 160.00, 2.00, 8.50, 14.70, '["breakfast","snack"]', true),
                    ('FOOD-TAO-XANH', 'Ổi lê giòn cắt múi', '1 quả vừa (200g)', 136.00, 5.00, 28.00, 1.80, '["snack"]', true),
                    ('FOOD-HAT-DIEU', 'Hạt điều Bình Phước rang mộc', '1 nắm nhỏ (28g)', 155.00, 5.20, 8.50, 12.00, '["snack"]', true),
                    ('FOOD-HANH-NHAN', 'Bắp nếp luộc nóng', '1 trái vừa (160g)', 172.00, 5.40, 36.00, 2.10, '["breakfast","snack"]', true)
                ) AS v(code, name, serving_unit, calories, protein_g, carb_g, fat_g, meal_tags_json, is_snack_allowed)
                WHERE f.code = v.code;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_daily_water_logs_amount_ml",
                table: "daily_water_logs");

            migrationBuilder.DropColumn(
                name: "image_url",
                table: "food_items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_daily_water_logs_amount_ml",
                table: "daily_water_logs",
                sql: "amount_ml >= 50 AND amount_ml <= 2000");
        }
    }
}

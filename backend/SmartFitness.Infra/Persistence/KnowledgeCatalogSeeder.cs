using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;

namespace SmartFitness.Infra.Persistence;

/// <summary>
/// Khởi tạo 12 tài liệu tri thức RAG (6 Public + 6 Internal), idempotent theo mã Code (BR-36 / BR-38).
/// </summary>
public static class KnowledgeCatalogSeeder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private sealed record KnowledgeSeedItem(
        string Code,
        string Title,
        string ContentChunk,
        KnowledgeVisibility Visibility,
        string[] Tags);

    private static readonly KnowledgeSeedItem[] Seeds =
    [
        // === 6 TÀI LIỆU PUBLIC (Mọi người dùng, kể cả hội viên chưa có gói/đóng băng/hết hạn) ===
        new(
            "PUB_OPENING_HOURS",
            "Giờ mở cửa phòng tập",
            "Phòng tập Smart Fitness mở cửa từ 05:00 đến 22:00 tất cả các ngày trong tuần (kể cả cuối tuần). Các ngày lễ Tết đặc biệt sẽ được thông báo trước trên ứng dụng và tại quầy Lễ tân.",
            KnowledgeVisibility.Public,
            ["giờ mở cửa", "05:00", "22:00", "thời gian hoạt động", "cuối tuần", "ngày lễ"]),
        new(
            "PUB_MEMBERSHIP_PAYMENT",
            "Cách đăng ký gói tập & thanh toán VNPay/tiền mặt",
            "Bạn có thể chọn gói hội viên hoặc gói PT trực tiếp tại mục Gói tập & Khuyến mãi trên ứng dụng, áp mã giảm giá nếu có và thanh toán trực tuyến qua VNPay (QR/thẻ) hoặc thanh toán tiền mặt tại quầy Lễ tân. Hóa đơn sẽ được cập nhật tự động sau khi xác nhận.",
            KnowledgeVisibility.Public,
            ["đăng ký gói tập", "thanh toán", "vnpay", "tiền mặt", "mua gói", "khuyến mãi", "hóa đơn"]),
        new(
            "PUB_BASIC_SAFETY",
            "Lưu ý an toàn tập luyện cơ bản",
            "Luôn khởi động 5–10 phút trước khi tập nặng, kiểm tra chốt khóa tạ và độ cao ghế phù hợp, giữ nhịp thở đều, bổ sung đủ nước và dừng tập ngay nếu thấy đau nhói hoặc chóng mặt. Nên trao đổi với nhân viên hoặc PT khi mới làm quen máy tập.",
            KnowledgeVisibility.Public,
            ["an toàn tập luyện", "khởi động", "uống nước", "đau nhói", "người mới", "chấn thương"]),
        new(
            "PUB_MEDICAL_DISCLAIMER",
            "Miễn trừ trách nhiệm y khoa & vai trò trợ lý AI",
            "Nội dung do trợ lý AI cung cấp chỉ mang tính tham khảo hỗ trợ tập luyện và dinh dưỡng, được tạo tự động bởi hệ thống AI Smart Fitness. Trợ lý không thay thế chẩn đoán hay tư vấn y khoa chuyên nghiệp, không kê đơn hoặc tư vấn dùng thuốc.",
            KnowledgeVisibility.Public,
            ["miễn trừ y khoa", "trợ lý ai", "bác sĩ", "kê đơn", "chẩn đoán", "tham khảo"]),
        new(
            "PUB_PWA_INSTALL",
            "Hướng dẫn cài đặt ứng dụng PWA Android/iOS",
            "Trên Android (Chrome): mở trang ứng dụng Smart Fitness, nhấn biểu tượng ba chấm hoặc nút Cài đặt ứng dụng rồi chọn Thêm vào màn hình chính. Trên iOS (Safari): nhấn nút Chia sẻ (biểu tượng mũi tên hướng lên) rồi chọn Thêm vào Màn hình chính để mở nhanh như ứng dụng di động.",
            KnowledgeVisibility.Public,
            ["cài đặt pwa", "android", "ios", "chrome", "safari", "thêm vào màn hình chính", "ứng dụng"]),
        new(
            "PUB_CONTACT_SUPPORT",
            "Kênh liên hệ & hỗ trợ quầy Lễ tân",
            "Nếu bạn cần tư vấn trực tiếp về gói tập, gia hạn, bảo lưu hoặc hỗ trợ kỹ thuật, hãy ghé quầy Lễ tân Smart Fitness trong khung giờ 05:00–22:00 hoặc bấm nút Chuyển sang PT / Hỗ trợ con người trong ứng dụng để kết nối nhân sự phụ trách.",
            KnowledgeVisibility.Public,
            ["liên hệ", "hỗ trợ", "lễ tân", "quầy hỗ trợ", "tư vấn", "gia hạn", "chăm sóc hội viên"]),

        // === 6 TÀI LIỆU INTERNAL (Chỉ hội viên Active và nhân sự Admin/Staff/PT) ===
        new(
            "INT_PT_BOOKING_CANCEL",
            "Quy định đặt lịch PT cố định 120 phút & hủy mốc 3 giờ",
            "Mỗi buổi tập PT được đặt cố định thời lượng 120 phút theo khung lịch trống của PT phụ trách. Hội viên hủy lịch trước mốc 3 giờ so với giờ bắt đầu sẽ được hoàn lại buổi tập; hủy muộn dưới 3 giờ hoặc vắng mặt không báo sẽ bị tính đã sử dụng buổi tập theo chính sách phòng tập.",
            KnowledgeVisibility.Internal,
            ["đặt lịch pt", "120 phút", "hủy lịch pt", "mốc 3 giờ", "3 giờ", "hoàn buổi", "vắng mặt"]),
        new(
            "INT_FREEZE_POLICY",
            "Quy trình bảo lưu gói tập từ 3 tháng (tối đa 30 ngày)",
            "Chính sách bảo lưu chỉ áp dụng cho gói hội viên có thời hạn từ 3 tháng trở lên, tổng số ngày bảo lưu tối đa 30 ngày trong vòng đời gói. Hội viên gửi yêu cầu tại quầy Lễ tân kèm ngày bắt đầu và ngày mở lại; trong thời gian bảo lưu, quyền check-in phòng tập tạm khóa và hạn gói được cộng bù tương ứng.",
            KnowledgeVisibility.Internal,
            ["bảo lưu", "tạm dừng gói", "3 tháng", "30 ngày", "đóng băng", "cộng bù hạn gói"]),
        new(
            "INT_EQUIPMENT_QR_REPORT",
            "Hướng dẫn quét QR thiết bị & báo máy bảo trì",
            "Hội viên Active có thể mở mục Quét QR thiết bị trên ứng dụng để xem tên máy, khu vực, trạng thái vận hành và hướng dẫn sử dụng an toàn. Khi phát hiện thiết bị hỏng hoặc kẹt chốt, hãy gửi báo cáo sự cố ngay trên màn hình thiết bị để đội ngũ kỹ thuật kiểm tra và chuyển trạng thái bảo trì.",
            KnowledgeVisibility.Internal,
            ["quét qr thiết bị", "báo máy bảo trì", "máy hỏng", "sự cố thiết bị", "hướng dẫn máy"]),
        new(
            "INT_PT_REASSIGNMENT",
            "Quy trình đổi PT phụ trách (giữ hoa hồng PT cũ)",
            "Khi hội viên cần đổi huấn luyện viên phụ trách gói PT đang hoạt động, hãy liên hệ quầy Lễ tân hoặc Admin để thực hiện chuyển giao. Toàn bộ buổi chưa dùng được chuyển sang PT mới phụ trách, trong khi hoa hồng bán gói của PT cũ (SellerPtId) vẫn được giữ nguyên bất biến.",
            KnowledgeVisibility.Internal,
            ["đổi pt", "chuyển pt phụ trách", "hoa hồng pt cũ", "sellerptid", "chuyển giao"]),
        new(
            "INT_STREAK_RULE",
            "Luật tính chuỗi ngày tập (Streak) — nghỉ 1 ngày giữ chuỗi",
            "Hội viên được ghi nhận 1 ngày vào chuỗi tập (Streak) khi hoàn thành toàn bộ bài tập và đủ số hiệp đề ra trong ngày rồi kết thúc buổi tập (hoặc khi check-in QR hợp lệ tại phòng tập). Hệ thống cho phép nghỉ phục hồi xen kẽ 1 ngày mà vẫn giữ nguyên chuỗi Streak; nếu nghỉ liên tiếp từ 2 ngày trở lên, chuỗi sẽ được đặt lại.",
            KnowledgeVisibility.Internal,
            ["streak", "chuỗi ngày tập", "nghỉ 1 ngày", "giữ chuỗi", "ngày nghỉ phục hồi", "hoàn thành bài tập"]),
        new(
            "INT_ACTIVE_FACILITIES",
            "Tiện ích & quy tắc khu vực tập hội viên Active",
            "Hội viên đang hoạt động (Active) được sử dụng đầy đủ khu tạ nặng, khu cáp đa năng, máy cardio, phòng tắm và tủ đồ cá nhân bằng mã QR check-in động dùng một lần. Vui lòng mang khăn tập, lau sạch ghế sau khi dùng, trả tạ về giá và không chia sẻ mã QR vào cửa cho người khác.",
            KnowledgeVisibility.Internal,
            ["tiện ích hội viên active", "khu vực tập", "qr check-in động", "tủ đồ", "phòng tắm", "nội quy"])
    ];

    public static async Task SeedAsync(IServiceProvider services, ILogger? logger = null, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SmartFitnessDbContext>();
        await SeedAsync(dbContext, logger, ct);
    }

    public static async Task SeedAsync(SmartFitnessDbContext dbContext, ILogger? logger = null, CancellationToken ct = default)
    {
        var existingCodes = await dbContext.KnowledgeDocs
            .AsNoTracking()
            .Select(d => d.Code)
            .ToListAsync(ct);
        var codeSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);

        var nowUtc = VietnamTime.NowUtc;
        var addedCount = 0;

        foreach (var seed in Seeds)
        {
            var upperCode = seed.Code.Trim().ToUpperInvariant();
            if (codeSet.Contains(upperCode))
            {
                continue;
            }

            dbContext.KnowledgeDocs.Add(new KnowledgeDoc
            {
                Id = Guid.NewGuid(),
                Code = upperCode,
                Title = seed.Title,
                ContentChunk = seed.ContentChunk,
                Visibility = seed.Visibility,
                TagsJson = JsonSerializer.Serialize(seed.Tags, JsonOptions),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            });
            codeSet.Add(upperCode);
            addedCount++;
        }

        if (addedCount > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        logger?.LogInformation(
            "Đã đồng bộ kho tri thức RAG: +{Added} tài liệu mới (tổng danh mục chuẩn: {Total}).",
            addedCount,
            Seeds.Length);
    }
}

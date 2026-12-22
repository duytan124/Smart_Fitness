using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Admin;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class AdminDashboardService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService,
    TimeProvider? timeProvider = null) : IAdminDashboardService
{
    public const int MaxDateRangeDays = 366;
    private const int PeakHourStart = 5;
    private const int PeakHourEnd = 22;

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task<AdminDashboardKpiDto> GetKpiAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);

        var windowStartUtc = VietnamStartOfDayUtc(from);
        var windowEndExclusiveUtc = VietnamStartOfDayUtc(to.AddDays(1));

        // BR-24: Doanh thu thực thu chỉ tính các hóa đơn có trạng thái Paid (loại trừ Pending/Failed/Expired).
        var paidInvoices = await dbContext.Invoices
            .AsNoTracking()
            .Where(i =>
                i.Status == InvoiceStatus.Paid &&
                i.PaidAt != null &&
                i.PaidAt.Value >= windowStartUtc &&
                i.PaidAt.Value < windowEndExclusiveUtc)
            .Select(i => new
            {
                i.FinalAmountVnd,
                i.PaymentMethod,
                PaidAt = i.PaidAt!.Value
            })
            .ToListAsync(ct);

        var totalRevenue = paidInvoices.Sum(i => i.FinalAmountVnd);
        var vnPayRevenue = paidInvoices
            .Where(i => i.PaymentMethod == PaymentMethod.VnPay)
            .Sum(i => i.FinalAmountVnd);
        var cashRevenue = paidInvoices
            .Where(i => i.PaymentMethod == PaymentMethod.Cash)
            .Sum(i => i.FinalAmountVnd);

        var paidByVnDate = paidInvoices
            .GroupBy(i => DateOnly.FromDateTime(VietnamTime.ToVietnamTime(i.PaidAt).DateTime))
            .ToDictionary(g => g.Key, g => g.ToList());

        var totalDays = to.DayNumber - from.DayNumber + 1;
        var dailyRevenues = new List<DailyRevenuePointDto>(totalDays);
        for (var i = 0; i < totalDays; i++)
        {
            var currentDate = from.AddDays(i);
            if (paidByVnDate.TryGetValue(currentDate, out var dayInvoices))
            {
                dailyRevenues.Add(new DailyRevenuePointDto(
                    Date: currentDate,
                    DateLabel: VietnamTime.FormatDate(currentDate),
                    TotalRevenueVnd: dayInvoices.Sum(x => x.FinalAmountVnd),
                    VnPayRevenueVnd: dayInvoices
                        .Where(x => x.PaymentMethod == PaymentMethod.VnPay)
                        .Sum(x => x.FinalAmountVnd),
                    CashRevenueVnd: dayInvoices
                        .Where(x => x.PaymentMethod == PaymentMethod.Cash)
                        .Sum(x => x.FinalAmountVnd),
                    PaidInvoicesCount: dayInvoices.Count));
            }
            else
            {
                dailyRevenues.Add(new DailyRevenuePointDto(
                    Date: currentDate,
                    DateLabel: VietnamTime.FormatDate(currentDate),
                    TotalRevenueVnd: 0m,
                    VnPayRevenueVnd: 0m,
                    CashRevenueVnd: 0m,
                    PaidInvoicesCount: 0));
            }
        }

        // Mật độ giờ cao điểm theo giờ Việt Nam (05:00..22:00 — đủ 18 khung giờ).
        var checkins = await dbContext.CheckinLogs
            .AsNoTracking()
            .Where(c =>
                c.Status == CheckinStatus.Success &&
                c.CheckedInAt >= windowStartUtc &&
                c.CheckedInAt < windowEndExclusiveUtc)
            .Select(c => c.CheckedInAt)
            .ToListAsync(ct);

        var checkinHourCounts = checkins
            .Select(ts => VietnamTime.ToVietnamTime(ts).Hour)
            .GroupBy(h => h)
            .ToDictionary(g => g.Key, g => g.Count());

        var peakHours = new List<PeakHourDensityDto>(PeakHourEnd - PeakHourStart + 1);
        for (var hour = PeakHourStart; hour <= PeakHourEnd; hour++)
        {
            peakHours.Add(new PeakHourDensityDto(
                Hour: hour,
                HourLabel: $"{hour:00}:00",
                CheckinCount: checkinHourCounts.GetValueOrDefault(hour, 0)));
        }

        // Tỷ lệ gia hạn: hội viên có >= 2 hóa đơn HV Paid / hội viên có >= 1 hóa đơn HV Paid (tính đến cuối kỳ).
        var paidHvMemberIds = await dbContext.Invoices
            .AsNoTracking()
            .Where(i =>
                i.Status == InvoiceStatus.Paid &&
                i.PlanKind == SubscriptionKind.Hv &&
                (i.PaidAt == null || i.PaidAt.Value < windowEndExclusiveUtc))
            .Select(i => i.MemberId)
            .ToListAsync(ct);

        var hvCountsByMember = paidHvMemberIds
            .GroupBy(id => id)
            .ToList();

        var totalDistinctPayingMembers = hvCountsByMember.Count;
        var renewedMembersCount = hvCountsByMember.Count(g => g.Count() >= 2);
        var renewalRatePercent = totalDistinctPayingMembers == 0
            ? 0m
            : Math.Round(
                (decimal)renewedMembersCount * 100m / totalDistinctPayingMembers,
                2,
                MidpointRounding.AwayFromZero);

        // Phân bố nguy cơ bỏ tập từ ngày đánh giá gần nhất.
        var latestAssessmentDate = await dbContext.ChurnRiskAssessments
            .AsNoTracking()
            .Select(a => (DateOnly?)a.AssessmentDate)
            .MaxAsync(ct);

        ChurnRiskDistributionDto churnDistribution;
        if (latestAssessmentDate.HasValue)
        {
            var latestLevels = await dbContext.ChurnRiskAssessments
                .AsNoTracking()
                .Where(a => a.AssessmentDate == latestAssessmentDate.Value)
                .Select(a => a.RiskLevel)
                .ToListAsync(ct);

            churnDistribution = new ChurnRiskDistributionDto(
                LowCount: latestLevels.Count(l => l == ChurnRiskLevel.Low),
                MediumCount: latestLevels.Count(l => l == ChurnRiskLevel.Medium),
                HighCount: latestLevels.Count(l => l == ChurnRiskLevel.High),
                AssessmentDate: latestAssessmentDate.Value);
        }
        else
        {
            churnDistribution = new ChurnRiskDistributionDto(0, 0, 0, null);
        }

        return new AdminDashboardKpiDto(
            FromDate: from,
            ToDate: to,
            TotalRevenueVnd: totalRevenue,
            VnPayRevenueVnd: vnPayRevenue,
            CashRevenueVnd: cashRevenue,
            PaidInvoicesCount: paidInvoices.Count,
            TotalDistinctPayingMembers: totalDistinctPayingMembers,
            RenewedMembersCount: renewedMembersCount,
            RenewalRatePercent: renewalRatePercent,
            TotalCheckinsInRange: checkins.Count,
            DailyRevenues: dailyRevenues,
            PeakHours: peakHours,
            ChurnDistribution: churnDistribution);
    }

    public async Task<ReportExportResult> ExportReportAsync(
        DateOnly from,
        DateOnly to,
        string format,
        Guid adminId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);

        var normalizedFormat = (format ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedFormat is not ("xlsx" or "csv"))
        {
            throw new DomainException(
                "INVALID_EXPORT_FORMAT",
                "Định dạng xuất báo cáo không hợp lệ. Chỉ hỗ trợ xlsx hoặc csv.",
                400);
        }

        var kpi = await GetKpiAsync(from, to, ct);

        // Chỉ đưa mã ẩn danh HV-XXXXXX vào báo cáo xuất để bảo vệ PII (BR-28 / BR-29).
        var latestChurnRows = kpi.ChurnDistribution.AssessmentDate.HasValue
            ? await dbContext.ChurnRiskAssessments
                .AsNoTracking()
                .Where(a => a.AssessmentDate == kpi.ChurnDistribution.AssessmentDate.Value)
                .OrderByDescending(a => a.RiskScore)
                .ThenByDescending(a => a.DaysSinceLastActivity)
                .ToListAsync(ct)
            : [];

        byte[] content;
        string contentType;
        string fileName;

        if (normalizedFormat == "xlsx")
        {
            content = BuildXlsxReport(kpi, latestChurnRows);
            contentType = SimpleXlsxBuilder.ContentType;
            fileName = $"bao-cao-quan-tri-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx";
        }
        else
        {
            content = BuildCsvReport(kpi, latestChurnRows);
            contentType = "text/csv; charset=utf-8";
            fileName = $"bao-cao-quan-tri-{from:yyyyMMdd}-{to:yyyyMMdd}.csv";
        }

        await eventLogService.LogAsync(
            actorId: adminId,
            actorRole: "Admin",
            action: "ADMIN_REPORT_EXPORTED",
            entity: "admin_reports",
            entityId: $"{from:yyyyMMdd}_{to:yyyyMMdd}_{normalizedFormat}",
            metadata: new
            {
                from = from.ToString("yyyy-MM-dd"),
                to = to.ToString("yyyy-MM-dd"),
                format = normalizedFormat,
                fileName,
                paidInvoicesCount = kpi.PaidInvoicesCount,
                totalRevenueVnd = kpi.TotalRevenueVnd,
                exportedAt = UtcNow.ToString("O")
            },
            ipAddress: ipAddress,
            ct: ct);

        return new ReportExportResult(content, contentType, fileName);
    }

    private static byte[] BuildXlsxReport(
        AdminDashboardKpiDto kpi,
        IReadOnlyList<Core.Entities.ChurnRiskAssessment> churnRows)
    {
        var kpiRows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Kỳ báo cáo", $"{VietnamTime.FormatDate(kpi.FromDate)} - {VietnamTime.FormatDate(kpi.ToDate)}", "Múi giờ Asia/Ho_Chi_Minh" },
            new object?[] { "Doanh thu thực thu (VNĐ)", kpi.TotalRevenueVnd, "Chỉ tính hóa đơn đã thanh toán (Paid)" },
            new object?[] { "Doanh thu VNPay (VNĐ)", kpi.VnPayRevenueVnd, "Hóa đơn thanh toán qua VNPay" },
            new object?[] { "Doanh thu Tiền mặt (VNĐ)", kpi.CashRevenueVnd, "Hóa đơn thu tại quầy lễ tân" },
            new object?[] { "Số hóa đơn đã thanh toán", kpi.PaidInvoicesCount, "Không gồm Pending/Failed/Expired" },
            new object?[] { "Tổng hội viên trả phí HV", kpi.TotalDistinctPayingMembers, "Có ít nhất 1 hóa đơn HV Paid" },
            new object?[] { "Hội viên gia hạn", kpi.RenewedMembersCount, "Có từ 2 hóa đơn HV Paid trở lên" },
            new object?[] { "Tỷ lệ gia hạn (%)", kpi.RenewalRatePercent, "Tỷ lệ hội viên quay lại gia hạn gói HV" },
            new object?[] { "Tổng lượt check-in thành công", kpi.TotalCheckinsInRange, "Trong kỳ báo cáo" },
            new object?[] { "Nguy cơ bỏ tập - Cao", kpi.ChurnDistribution.HighCount, FormatChurnDateNote(kpi.ChurnDistribution.AssessmentDate) },
            new object?[] { "Nguy cơ bỏ tập - Trung bình", kpi.ChurnDistribution.MediumCount, FormatChurnDateNote(kpi.ChurnDistribution.AssessmentDate) },
            new object?[] { "Nguy cơ bỏ tập - Thấp", kpi.ChurnDistribution.LowCount, FormatChurnDateNote(kpi.ChurnDistribution.AssessmentDate) }
        };

        var dailyRows = kpi.DailyRevenues
            .Select(d => (IReadOnlyList<object?>)[
                d.DateLabel,
                d.TotalRevenueVnd,
                d.VnPayRevenueVnd,
                d.CashRevenueVnd,
                d.PaidInvoicesCount
            ])
            .ToList();

        var peakRows = kpi.PeakHours
            .Select(h => (IReadOnlyList<object?>)[
                h.HourLabel,
                h.CheckinCount
            ])
            .ToList();

        var churnSheetRows = churnRows
            .Select(c =>
            {
                var reasons = ChurnService.DeserializeReasons(c.TopReasonsJson);
                var reasonsText = reasons.Count == 0
                    ? "Không có cảnh báo"
                    : string.Join("; ", reasons.Select(r => r.LabelVi));
                var approvedText = c.AdminApprovedAt.HasValue
                    ? VietnamTime.FormatDate(c.AdminApprovedAt.Value) + " " + VietnamTime.FormatTime(c.AdminApprovedAt.Value)
                    : "Chưa phê duyệt";

                return (IReadOnlyList<object?>)[
                    ChurnService.FormatMaskedCode(c.MemberId),
                    VietnamTime.FormatDate(c.AssessmentDate),
                    c.Mode.ToVietnameseLabel(),
                    c.RiskScore,
                    c.RiskLevel.ToVietnameseLabel(),
                    c.DaysSinceLastActivity,
                    reasonsText,
                    approvedText
                ];
            })
            .ToList();

        var sheets = new List<XlsxSheet>
        {
            new(
                Name: "Tổng quan KPI",
                Headers: ["Chỉ số", "Giá trị", "Ghi chú"],
                Rows: kpiRows),
            new(
                Name: "Doanh thu ngày",
                Headers: ["Ngày", "Tổng doanh thu (VNĐ)", "VNPay (VNĐ)", "Tiền mặt (VNĐ)", "Số hóa đơn"],
                Rows: dailyRows),
            new(
                Name: "Giờ cao điểm",
                Headers: ["Khung giờ", "Số lượt check-in"],
                Rows: peakRows),
            new(
                Name: "Nguy cơ bỏ tập",
                Headers: ["Mã hội viên", "Ngày đánh giá", "Chế độ", "Điểm nguy cơ", "Mức độ", "Số ngày vắng mặt", "Lý do chính", "Phê duyệt giữ chân"],
                Rows: churnSheetRows)
        };

        return SimpleXlsxBuilder.Build(sheets);
    }

    private static byte[] BuildCsvReport(
        AdminDashboardKpiDto kpi,
        IReadOnlyList<Core.Entities.ChurnRiskAssessment> churnRows)
    {
        var sb = new StringBuilder();
        AppendCsvRow(sb, ["Nhóm", "Mốc / Chỉ số", "Tổng doanh thu (VNĐ)", "VNPay (VNĐ)", "Tiền mặt (VNĐ)", "Số lượng / Tỷ lệ", "Ghi chú"]);

        AppendCsvRow(sb, ["KPI", "Doanh thu thực thu", FormatDecimal(kpi.TotalRevenueVnd), FormatDecimal(kpi.VnPayRevenueVnd), FormatDecimal(kpi.CashRevenueVnd), kpi.PaidInvoicesCount.ToString(CultureInfo.InvariantCulture), "Chỉ tính hóa đơn Paid"]);
        AppendCsvRow(sb, ["KPI", "Tỷ lệ gia hạn (%)", string.Empty, string.Empty, string.Empty, FormatDecimal(kpi.RenewalRatePercent), $"{kpi.RenewedMembersCount}/{kpi.TotalDistinctPayingMembers} hội viên HV"]);
        AppendCsvRow(sb, ["KPI", "Tổng lượt check-in", string.Empty, string.Empty, string.Empty, kpi.TotalCheckinsInRange.ToString(CultureInfo.InvariantCulture), $"{VietnamTime.FormatDate(kpi.FromDate)} - {VietnamTime.FormatDate(kpi.ToDate)}"]);
        AppendCsvRow(sb, ["KPI", "Nguy cơ bỏ tập cao", string.Empty, string.Empty, string.Empty, kpi.ChurnDistribution.HighCount.ToString(CultureInfo.InvariantCulture), FormatChurnDateNote(kpi.ChurnDistribution.AssessmentDate)]);

        foreach (var day in kpi.DailyRevenues)
        {
            AppendCsvRow(sb, [
                "Doanh thu ngày",
                day.DateLabel,
                FormatDecimal(day.TotalRevenueVnd),
                FormatDecimal(day.VnPayRevenueVnd),
                FormatDecimal(day.CashRevenueVnd),
                day.PaidInvoicesCount.ToString(CultureInfo.InvariantCulture),
                string.Empty
            ]);
        }

        foreach (var peak in kpi.PeakHours)
        {
            AppendCsvRow(sb, [
                "Giờ cao điểm",
                peak.HourLabel,
                string.Empty,
                string.Empty,
                string.Empty,
                peak.CheckinCount.ToString(CultureInfo.InvariantCulture),
                "Lượt check-in thành công"
            ]);
        }

        foreach (var item in churnRows)
        {
            var reasons = ChurnService.DeserializeReasons(item.TopReasonsJson);
            var reasonNote = reasons.Count == 0
                ? "Không có cảnh báo"
                : string.Join("; ", reasons.Select(r => r.LabelVi));

            AppendCsvRow(sb, [
                "Nguy cơ bỏ tập",
                ChurnService.FormatMaskedCode(item.MemberId),
                string.Empty,
                string.Empty,
                string.Empty,
                FormatDecimal(item.RiskScore),
                $"{item.RiskLevel.ToVietnameseLabel()} | {item.DaysSinceLastActivity} ngày vắng mặt | {reasonNote}"
            ]);
        }

        var bodyBytes = Utf8NoBom.GetBytes(sb.ToString());
        var result = new byte[Utf8Bom.Length + bodyBytes.Length];
        Buffer.BlockCopy(Utf8Bom, 0, result, 0, Utf8Bom.Length);
        Buffer.BlockCopy(bodyBytes, 0, result, Utf8Bom.Length, bodyBytes.Length);
        return result;
    }

    private static void AppendCsvRow(StringBuilder sb, IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(EscapeCsvField(fields[i]));
        }

        sb.Append("\r\n");
    }

    private static string EscapeCsvField(string? value)
    {
        var text = value ?? string.Empty;
        var mustQuote = text.Contains(',') || text.Contains('"') || text.Contains('\r') || text.Contains('\n');
        if (!mustQuote)
        {
            return text;
        }

        return $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static string FormatDecimal(decimal value) =>
        value == Math.Truncate(value)
            ? decimal.Truncate(value).ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string FormatChurnDateNote(DateOnly? assessmentDate) =>
        assessmentDate.HasValue
            ? $"Đánh giá ngày {VietnamTime.FormatDate(assessmentDate.Value)}"
            : "Chưa có dữ liệu đánh giá";

    private static void ValidateDateRange(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new DomainException(
                "INVALID_DATE_RANGE",
                "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.",
                400);
        }

        if (to.DayNumber - from.DayNumber > MaxDateRangeDays)
        {
            throw new DomainException(
                "DATE_RANGE_TOO_LARGE",
                $"Khoảng thời gian thống kê tối đa {MaxDateRangeDays} ngày.",
                400);
        }
    }

    private static DateTimeOffset VietnamStartOfDayUtc(DateOnly date)
    {
        var localDateTime = date.ToDateTime(TimeOnly.MinValue);
        var offset = VietnamTime.TimeZone.GetUtcOffset(localDateTime);
        return new DateTimeOffset(localDateTime, offset).ToUniversalTime();
    }
}

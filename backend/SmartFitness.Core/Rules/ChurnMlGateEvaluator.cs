using System.Globalization;
using SmartFitness.Core.DTOs.Admin;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

public sealed record ChurnMlGateMetrics(
    int MonthsOfData,
    int DistinctMembers,
    int ChurnSampleCount,
    decimal? LatestAuc = null,
    decimal? LatestRecall = null,
    decimal? LatestPrecision = null,
    decimal? LatestFprGap = null);

/// <summary>
/// Bộ đánh giá điều kiện mở khóa mô hình ML (LightGBM) theo TBD-05.
/// Tuyệt đối không ngụy tạo chỉ số ML — nếu chưa huấn luyện mô hình sẽ trả về null và "Chưa có mô hình".
/// </summary>
public static class ChurnMlGateEvaluator
{
    public const int MinMonthsOfData = 6;
    public const int MinDistinctMembers = 300;
    public const int MinChurnSampleCount = 50;
    public const decimal MinAuc = 0.75m;
    public const decimal MinRecall = 0.70m;
    public const decimal MinPrecision = 0.65m;
    public const decimal MaxFprGap = 0.10m;

    private const string NoModelText = "Chưa có mô hình";
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    public static ChurnMlGateStatusDto Evaluate(ChurnMlGateMetrics metrics, DateTimeOffset evaluatedAtUtc)
    {
        var monthsOfData = Math.Max(0, metrics.MonthsOfData);
        var distinctMembers = Math.Max(0, metrics.DistinctMembers);
        var churnSamples = Math.Max(0, metrics.ChurnSampleCount);

        var criteria = new List<ChurnMlGateCriterionDto>
        {
            new(
                Key: "MONTHS_OF_DATA",
                Label: "Thời lượng dữ liệu lịch sử",
                Threshold: $"≥ {MinMonthsOfData} tháng",
                ActualDisplay: $"{monthsOfData} tháng",
                Passed: monthsOfData >= MinMonthsOfData,
                Note: monthsOfData >= MinMonthsOfData
                    ? "Đã đạt ngưỡng dữ liệu theo thời gian."
                    : "Cần tích lũy thêm dữ liệu vận hành thực tế."),
            new(
                Key: "DISTINCT_MEMBERS",
                Label: "Số lượng hội viên phân biệt",
                Threshold: $"≥ {MinDistinctMembers} hội viên",
                ActualDisplay: $"{distinctMembers} hội viên",
                Passed: distinctMembers >= MinDistinctMembers,
                Note: distinctMembers >= MinDistinctMembers
                    ? "Đã đạt kích thước tập hội viên tối thiểu."
                    : "Cần mở rộng dữ liệu hội viên có gói tập."),
            new(
                Key: "CHURN_SAMPLES",
                Label: "Số mẫu rời bỏ (churn)",
                Threshold: $"≥ {MinChurnSampleCount} mẫu",
                ActualDisplay: $"{churnSamples} mẫu",
                Passed: churnSamples >= MinChurnSampleCount,
                Note: churnSamples >= MinChurnSampleCount
                    ? "Đủ số mẫu dương để kiểm định."
                    : "Cần thêm mẫu hội viên hết hạn không gia hạn."),
            new(
                Key: "AUC",
                Label: "Chỉ số AUC-ROC",
                Threshold: $"≥ {MinAuc.ToString("0.00", ViCulture)}",
                ActualDisplay: metrics.LatestAuc.HasValue
                    ? metrics.LatestAuc.Value.ToString("0.00", ViCulture)
                    : NoModelText,
                Passed: metrics.LatestAuc.HasValue && metrics.LatestAuc.Value >= MinAuc,
                Note: metrics.LatestAuc.HasValue
                    ? "Lấy từ lần kiểm định ngoại tuyến gần nhất."
                    : "Chưa huấn luyện mô hình ML; không hiển thị số liệu giả."),
            new(
                Key: "RECALL",
                Label: "Độ bao phủ (Recall)",
                Threshold: $"≥ {MinRecall.ToString("0.00", ViCulture)}",
                ActualDisplay: metrics.LatestRecall.HasValue
                    ? metrics.LatestRecall.Value.ToString("0.00", ViCulture)
                    : NoModelText,
                Passed: metrics.LatestRecall.HasValue && metrics.LatestRecall.Value >= MinRecall,
                Note: metrics.LatestRecall.HasValue
                    ? "Lấy từ lần kiểm định ngoại tuyến gần nhất."
                    : "Chưa huấn luyện mô hình ML; không hiển thị số liệu giả."),
            new(
                Key: "PRECISION",
                Label: "Độ chính xác (Precision)",
                Threshold: $"≥ {MinPrecision.ToString("0.00", ViCulture)}",
                ActualDisplay: metrics.LatestPrecision.HasValue
                    ? metrics.LatestPrecision.Value.ToString("0.00", ViCulture)
                    : NoModelText,
                Passed: metrics.LatestPrecision.HasValue && metrics.LatestPrecision.Value >= MinPrecision,
                Note: metrics.LatestPrecision.HasValue
                    ? "Lấy từ lần kiểm định ngoại tuyến gần nhất."
                    : "Chưa huấn luyện mô hình ML; không hiển thị số liệu giả."),
            new(
                Key: "FPR_GAP",
                Label: "Chênh lệch tỷ lệ dương tính giả (FPR gap)",
                Threshold: $"≤ {(MaxFprGap * 100m).ToString("0", ViCulture)}%",
                ActualDisplay: metrics.LatestFprGap.HasValue
                    ? $"{(metrics.LatestFprGap.Value * 100m).ToString("0.0", ViCulture)}%"
                    : NoModelText,
                Passed: metrics.LatestFprGap.HasValue && metrics.LatestFprGap.Value <= MaxFprGap,
                Note: metrics.LatestFprGap.HasValue
                    ? "Kiểm tra độ công bằng giữa các nhóm hội viên."
                    : "Chưa huấn luyện mô hình ML; không hiển thị số liệu giả.")
        };

        var isEligible = criteria.All(c => c.Passed);
        var currentMode = ChurnAssessmentMode.RuleBased;
        var messageVi = isEligible
            ? "Đã đạt đủ 7 tiêu chí kiểm định TBD-05 — sẵn sàng xem xét chuyển đổi sang chế độ ML (LightGBM)."
            : "Chưa đủ điều kiện dữ liệu/kiểm định TBD-05 — đang vận hành chế độ Rule-based.";

        return new ChurnMlGateStatusDto(
            IsEligible: isEligible,
            CurrentMode: currentMode.ToString(),
            CurrentModeLabel: currentMode.ToVietnameseLabel(),
            MessageVi: messageVi,
            MonthsOfData: monthsOfData,
            DistinctMembers: distinctMembers,
            ChurnSampleCount: churnSamples,
            LatestAuc: metrics.LatestAuc,
            LatestRecall: metrics.LatestRecall,
            LatestPrecision: metrics.LatestPrecision,
            LatestFprGap: metrics.LatestFprGap,
            EvaluatedAt: evaluatedAtUtc,
            Criteria: criteria);
    }
}

using SmartFitness.Core.DTOs.Admin;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

public sealed record ChurnRuleInput(
    int DaysSinceLastActivity,
    int CheckinsLast7Days,
    int CheckinsPrev7Days,
    int? DaysUntilHvExpiry);

public sealed record ChurnRuleResult(
    decimal RiskScore,
    ChurnRiskLevel RiskLevel,
    IReadOnlyList<ChurnReasonDto> TopReasons);

/// <summary>
/// Động cơ đánh giá nguy cơ bỏ tập dạng Rule-based (REQ-39 / BR-29).
/// Thuần hàm tĩnh, minh bạch và giải thích tối đa 3 lý do chính.
/// </summary>
public static class ChurnRuleEngine
{
    public const decimal HighRiskThreshold = 65m;
    public const decimal MediumRiskThreshold = 35m;
    public const int MaxTopReasons = 3;

    public static ChurnRuleResult Evaluate(ChurnRuleInput input)
    {
        var daysInactive = Math.Max(0, input.DaysSinceLastActivity);
        var last7 = Math.Max(0, input.CheckinsLast7Days);
        var prev7 = Math.Max(0, input.CheckinsPrev7Days);

        var score = 0;
        var reasons = new List<(ChurnReasonDto Reason, int Order)>();

        if (daysInactive >= 7)
        {
            score += 50;
            reasons.Add((
                new ChurnReasonDto(
                    "INACTIVE_7_DAYS",
                    $"Vắng mặt {daysInactive} ngày liên tiếp",
                    50),
                0));
        }

        if (daysInactive >= 14)
        {
            score += 20;
            reasons.Add((
                new ChurnReasonDto(
                    "INACTIVE_14_DAYS",
                    "Vắng mặt kéo dài từ 2 tuần trở lên",
                    20),
                1));
        }

        if (prev7 > 0 && last7 < prev7)
        {
            score += 20;
            reasons.Add((
                new ChurnReasonDto(
                    "FREQUENCY_DROP",
                    $"Tần suất check-in giảm từ {prev7} xuống {last7} lượt/tuần",
                    20),
                2));
        }

        if (input.DaysUntilHvExpiry.HasValue && input.DaysUntilHvExpiry.Value <= 10)
        {
            var daysLeft = Math.Max(0, input.DaysUntilHvExpiry.Value);
            score += 15;
            reasons.Add((
                new ChurnReasonDto(
                    "HV_EXPIRING_SOON",
                    $"Gói hội viên sắp hết hạn trong {daysLeft} ngày",
                    15),
                3));
        }

        var clampedScore = Math.Clamp((decimal)score, 0m, 100m);
        var riskLevel = ResolveRiskLevel(clampedScore);

        var topReasons = reasons
            .OrderByDescending(x => x.Reason.Weight)
            .ThenBy(x => x.Order)
            .Take(MaxTopReasons)
            .Select(x => x.Reason)
            .ToList();

        return new ChurnRuleResult(clampedScore, riskLevel, topReasons);
    }

    public static ChurnRiskLevel ResolveRiskLevel(decimal riskScore)
    {
        if (riskScore >= HighRiskThreshold)
        {
            return ChurnRiskLevel.High;
        }

        if (riskScore >= MediumRiskThreshold)
        {
            return ChurnRiskLevel.Medium;
        }

        return ChurnRiskLevel.Low;
    }
}

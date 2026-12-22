namespace SmartFitness.Core.Enums;

public enum ChurnAssessmentMode
{
    RuleBased,
    MlLightGbm
}

public enum ChurnRiskLevel
{
    Low,
    Medium,
    High
}

public static class ChurnEnumLabels
{
    public static readonly IReadOnlyDictionary<ChurnAssessmentMode, string> ModeVietnamese =
        new Dictionary<ChurnAssessmentMode, string>
        {
            [ChurnAssessmentMode.RuleBased] = "Rule-based",
            [ChurnAssessmentMode.MlLightGbm] = "ML (LightGBM)"
        };

    public static readonly IReadOnlyDictionary<ChurnRiskLevel, string> RiskLevelVietnamese =
        new Dictionary<ChurnRiskLevel, string>
        {
            [ChurnRiskLevel.Low] = "Thấp",
            [ChurnRiskLevel.Medium] = "Trung bình",
            [ChurnRiskLevel.High] = "Cao"
        };

    public static string ToVietnameseLabel(this ChurnAssessmentMode mode) =>
        ModeVietnamese.TryGetValue(mode, out var label) ? label : mode.ToString();

    public static string ToVietnameseLabel(this ChurnRiskLevel level) =>
        RiskLevelVietnamese.TryGetValue(level, out var label) ? label : level.ToString();
}

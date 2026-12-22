using System.Globalization;
using System.Text.RegularExpressions;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Quy tắc thuần về điểm vi phạm PT (TBD-07) và chuyển đổi kỳ lương YYYY-MM theo múi giờ Asia/Ho_Chi_Minh.
/// </summary>
public static partial class PtViolationRules
{
    public const decimal WarningThreshold = 2.0m;
    public const decimal HighRiskThreshold = 3.0m;
    public const int ExplanationWindowHours = 24;

    public const string RiskNormal = "Normal";
    public const string RiskWarning = "Warning";
    public const string RiskHighRisk = "HighRisk";

    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])$", RegexOptions.CultureInvariant)]
    private static partial Regex YearMonthRegex();

    public static decimal PointsFor(PtViolationType type) => type switch
    {
        PtViolationType.CancelGe3h => 0.5m,
        PtViolationType.CancelLt3h => 1.0m,
        PtViolationType.PtNoShow => 2.0m,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Loại vi phạm huấn luyện viên không hợp lệ.")
    };

    public static string ComputeRiskLevel(decimal activePoints)
    {
        if (activePoints >= HighRiskThreshold)
        {
            return RiskHighRisk;
        }

        if (activePoints >= WarningThreshold)
        {
            return RiskWarning;
        }

        return RiskNormal;
    }

    public static string RiskLevelToVietnameseLabel(string riskLevel) => riskLevel switch
    {
        RiskHighRisk => "Rủi ro cao",
        RiskWarning => "Cảnh báo",
        _ => "Bình thường"
    };

    public static int RiskRank(string riskLevel) => riskLevel switch
    {
        RiskHighRisk => 2,
        RiskWarning => 1,
        _ => 0
    };

    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) ParseYearMonth(string yearMonth)
    {
        var trimmed = yearMonth?.Trim() ?? string.Empty;
        if (!YearMonthRegex().IsMatch(trimmed))
        {
            throw new DomainException(
                "INVALID_YEAR_MONTH",
                "Kỳ lương không hợp lệ. Vui lòng nhập theo định dạng YYYY-MM (ví dụ: 2026-03).",
                400);
        }

        var parts = trimmed.Split('-');
        var year = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var month = int.Parse(parts[1], CultureInfo.InvariantCulture);

        if (year < 2000 || year > 2100)
        {
            throw new DomainException(
                "INVALID_YEAR_MONTH",
                "Năm của kỳ lương không hợp lệ (chỉ chấp nhận từ 2000 đến 2100).",
                400);
        }

        var startLocal = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var nextLocal = startLocal.AddMonths(1);

        var startOffset = VietnamTime.TimeZone.GetUtcOffset(startLocal);
        var nextOffset = VietnamTime.TimeZone.GetUtcOffset(nextLocal);

        var startUtc = new DateTimeOffset(startLocal, startOffset).ToUniversalTime();
        var endUtc = new DateTimeOffset(nextLocal, nextOffset).ToUniversalTime();

        return (startUtc, endUtc);
    }

    public static string CurrentVietnamYearMonth() =>
        VietnamTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}

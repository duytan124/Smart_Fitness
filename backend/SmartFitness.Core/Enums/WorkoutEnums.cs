namespace SmartFitness.Core.Enums;

public enum WorkoutPlanSource
{
    PtManual,
    PtAiExtract
}

public enum WorkoutPlanStatus
{
    Draft,
    Published
}

public static class WorkoutPlanLabels
{
    public static string ToVietnameseLabel(this WorkoutPlanSource source) => source switch
    {
        WorkoutPlanSource.PtManual => "PT soạn thủ công",
        WorkoutPlanSource.PtAiExtract => "Bóc tách AI (PT rà soát)",
        _ => source.ToString()
    };

    public static string ToVietnameseLabel(this WorkoutPlanStatus status) => status switch
    {
        WorkoutPlanStatus.Draft => "Bản nháp",
        WorkoutPlanStatus.Published => "Đã xuất bản",
        _ => status.ToString()
    };

    public static bool TryParseSource(string? raw, out WorkoutPlanSource source)
    {
        source = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out source)
            && Enum.IsDefined(source);
    }

    public static bool TryParseStatus(string? raw, out WorkoutPlanStatus status)
    {
        status = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out status)
            && Enum.IsDefined(status);
    }
}

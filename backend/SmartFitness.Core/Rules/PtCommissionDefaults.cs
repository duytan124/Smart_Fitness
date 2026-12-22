using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Quy định tỷ lệ hoa hồng mặc định và trần hoa hồng PT theo TBD-02.
/// </summary>
public static class PtCommissionDefaults
{
    public const decimal MinCommissionPercent = 0m;
    public const decimal MaxCommissionPercent = 30m;

    public static decimal DefaultForTier(PtTier tier) => tier switch
    {
        PtTier.Junior => 5m,
        PtTier.Senior => 8m,
        PtTier.Master => 10m,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), tier, "Hạng PT không hợp lệ.")
    };
}

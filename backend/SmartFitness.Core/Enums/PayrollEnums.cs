namespace SmartFitness.Core.Enums;

public enum PayrollPeriodStatus
{
    Draft,
    Locked
}

public enum PayrollLineKind
{
    Session,
    Commission,
    Adjustment
}

public enum PtViolationType
{
    CancelGe3h,
    CancelLt3h,
    PtNoShow
}

public static class PayrollLabels
{
    public static string ToVietnameseLabel(this PayrollPeriodStatus status) => status switch
    {
        PayrollPeriodStatus.Draft => "Bản nháp",
        PayrollPeriodStatus.Locked => "Đã chốt",
        _ => status.ToString()
    };

    public static string ToVietnameseLabel(this PayrollLineKind kind) => kind switch
    {
        PayrollLineKind.Session => "Tiền buổi dạy",
        PayrollLineKind.Commission => "Hoa hồng bán gói",
        PayrollLineKind.Adjustment => "Bù trừ kỳ trước",
        _ => kind.ToString()
    };

    public static string ToVietnameseLabel(this PtViolationType type) => type switch
    {
        PtViolationType.CancelGe3h => "Hủy lịch trước ≥ 3 giờ",
        PtViolationType.CancelLt3h => "Hủy lịch muộn < 3 giờ",
        PtViolationType.PtNoShow => "PT vắng mặt không phép",
        _ => type.ToString()
    };
}

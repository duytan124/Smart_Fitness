namespace SmartFitness.Core.Enums;

public enum PtBookingStatus
{
    Pending,
    Approved,
    Rejected,
    ExpiredApproval,
    Cancelled,
    LateCancelled,
    MemberNoShow,
    PtCompletedPendingMember,
    Completed,
    PtNoShowPendingResolution,
    DisputedPendingResolution
}

public static class PtBookingStatusLabels
{
    public static readonly IReadOnlyDictionary<PtBookingStatus, string> Vietnamese =
        new Dictionary<PtBookingStatus, string>
        {
            [PtBookingStatus.Pending] = "Chờ PT duyệt",
            [PtBookingStatus.Approved] = "Đã duyệt",
            [PtBookingStatus.Rejected] = "PT từ chối",
            [PtBookingStatus.ExpiredApproval] = "Hết hạn duyệt",
            [PtBookingStatus.Cancelled] = "Đã hủy",
            [PtBookingStatus.LateCancelled] = "Hủy muộn",
            [PtBookingStatus.MemberNoShow] = "Hội viên vắng mặt",
            [PtBookingStatus.PtCompletedPendingMember] = "Chờ hội viên xác nhận",
            [PtBookingStatus.Completed] = "Hoàn tất",
            [PtBookingStatus.PtNoShowPendingResolution] = "PT vắng mặt (chờ xử lý)",
            [PtBookingStatus.DisputedPendingResolution] = "Đang khiếu nại (chờ xử lý)"
        };

    public static string ToVietnameseLabel(this PtBookingStatus status) =>
        Vietnamese.TryGetValue(status, out var label) ? label : status.ToString();
}

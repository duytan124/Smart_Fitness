using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Máy trạng thái thuần túy và các ngưỡng thời gian cho vòng đời buổi tập PT (BR-17, BR-18, BR-19, BR-35).
/// </summary>
public static class PtBookingStateMachine
{
    public const int CancelThresholdHours = 3;
    public const int NoShowGraceMinutes = 15;
    public const int PtCompleteWindowHours = 24;
    public const int MemberConfirmWindowHours = 24;
    public const int DisputeWindowHours = 24;

    /// <summary>
    /// BR-17: Hủy/đổi lịch trước giờ bắt đầu tối thiểu 3 giờ được miễn phí.
    /// </summary>
    public static bool IsEarlyCancel(DateTimeOffset startAt, DateTimeOffset nowUtc) =>
        startAt.ToUniversalTime() - nowUtc.ToUniversalTime() >= TimeSpan.FromHours(CancelThresholdHours);

    /// <summary>
    /// BR-18: Chỉ được báo vắng mặt (HV hoặc PT) sau giờ bắt đầu ít nhất 15 phút.
    /// </summary>
    public static bool CanReportNoShow(DateTimeOffset startAt, DateTimeOffset nowUtc) =>
        nowUtc.ToUniversalTime() >= startAt.ToUniversalTime().AddMinutes(NoShowGraceMinutes);

    /// <summary>
    /// BR-19: PT chỉ được báo hoàn thành trong khoảng [EndAt, EndAt + 24h].
    /// </summary>
    public static bool CanPtComplete(DateTimeOffset endAt, DateTimeOffset nowUtc)
    {
        var now = nowUtc.ToUniversalTime();
        var end = endAt.ToUniversalTime();
        return now >= end && now <= end.AddHours(PtCompleteWindowHours);
    }

    /// <summary>
    /// BR-18: Hội viên chỉ được khiếu nại trạng thái HV vắng mặt khi còn trong hạn 24 giờ.
    /// </summary>
    public static bool CanDisputeMemberNoShow(DateTimeOffset? disputeDeadlineAt, DateTimeOffset nowUtc) =>
        disputeDeadlineAt.HasValue && nowUtc.ToUniversalTime() <= disputeDeadlineAt.Value.ToUniversalTime();

    /// <summary>
    /// BR-19: Chỉ xác nhận hoặc khiếu nại hoàn thành khi đang ở trạng thái chờ hội viên xác nhận.
    /// </summary>
    public static bool CanDisputeOrConfirmCompletion(PtBookingStatus status) =>
        status == PtBookingStatus.PtCompletedPendingMember;

    /// <summary>
    /// Kiểm tra còn trong thời hạn khiếu nại đối với trạng thái chờ hội viên xác nhận.
    /// </summary>
    public static bool CanDisputeCompletion(
        PtBookingStatus status,
        DateTimeOffset? memberConfirmDeadlineAt,
        DateTimeOffset nowUtc) =>
        CanDisputeOrConfirmCompletion(status) &&
        memberConfirmDeadlineAt.HasValue &&
        nowUtc.ToUniversalTime() <= memberConfirmDeadlineAt.Value.ToUniversalTime();
}

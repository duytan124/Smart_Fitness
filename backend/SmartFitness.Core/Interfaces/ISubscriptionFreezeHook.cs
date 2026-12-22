namespace SmartFitness.Core.Interfaces;

/// <summary>
/// Điểm mở rộng để M4 kiểm tra và hủy lịch PT đang chờ duyệt (Pending) hoặc chặn 409 nếu có lịch đã duyệt (Approved) trong khoảng bảo lưu.
/// </summary>
public interface ISubscriptionFreezeHook
{
    Task ValidateAndHandleBookingsOnFreezeAsync(
        Guid memberId,
        Guid subscriptionId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);
}

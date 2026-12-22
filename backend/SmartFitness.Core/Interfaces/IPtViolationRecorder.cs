namespace SmartFitness.Core.Interfaces;

/// <summary>
/// Ghi nhận vi phạm của huấn luyện viên (nhánh #13 đăng ký triển khai ghi vào bảng pt_violation_ledger).
/// </summary>
public interface IPtViolationRecorder
{
    Task RecordAsync(
        Guid ptId,
        Guid? bookingId,
        string violationType, // "CancelGe3h" | "CancelLt3h" | "PtNoShow"
        string reason,
        DateTimeOffset occurredAtUtc,
        CancellationToken ct = default);
}

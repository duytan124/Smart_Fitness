namespace SmartFitness.Core.Interfaces;

/// <summary>
/// Điểm mở rộng để M7 chuyển luồng chat trực tiếp giữa hội viên và PT cũ sang chế độ chỉ đọc khi đổi PT phụ trách.
/// </summary>
public interface IPtReassignmentHook
{
    Task OnPtReassignedAsync(
        Guid subscriptionId,
        Guid memberId,
        Guid oldPtId,
        Guid newPtId,
        CancellationToken ct = default);
}

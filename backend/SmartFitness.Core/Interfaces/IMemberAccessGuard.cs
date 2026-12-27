namespace SmartFitness.Core.Interfaces;

/// <summary>
/// Kiểm soát quyền truy cập của Huấn luyện viên (PT) đối với dữ liệu cá nhân của hội viên,
/// ngăn chặn lỗ hổng IDOR khi PT truy cập hội viên không được phân công phụ trách.
/// </summary>
public interface IMemberAccessGuard
{
    Task<bool> IsPtAssignedToMemberAsync(Guid ptId, Guid memberId, CancellationToken ct = default);

    Task EnsurePtCanAccessMemberAsync(Guid ptId, Guid memberId, CancellationToken ct = default);
}

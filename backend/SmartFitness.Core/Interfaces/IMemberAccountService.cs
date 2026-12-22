using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;

namespace SmartFitness.Core.Interfaces;

public interface IMemberAccountService
{
    Task<PagedResult<MemberSummaryDto>> ListMembersAsync(
        string? search,
        bool? isLocked,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<MemberSummaryDto> LockAsync(
        Guid memberId,
        string reason,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MemberSummaryDto> UnlockAsync(
        Guid memberId,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);
}

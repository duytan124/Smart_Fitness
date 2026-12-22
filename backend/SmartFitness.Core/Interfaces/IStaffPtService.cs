using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Profiles;

namespace SmartFitness.Core.Interfaces;

public interface IStaffPtService
{
    Task<PagedResult<StaffSummaryDto>> ListStaffAsync(
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<StaffSummaryDto> CreateStaffAsync(
        CreateStaffRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<StaffSummaryDto> UpdateStaffAsync(
        Guid userId,
        UpdateStaffRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PagedResult<PtSummaryDto>> ListPtsAsync(
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<PtSummaryDto> CreatePtAsync(
        CreatePtRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PtSummaryDto> UpdatePtAsync(
        Guid userId,
        UpdatePtRequest request,
        Guid actorId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IReadOnlyList<PublicPtDto>> ListPublicPtsAsync(CancellationToken ct = default);
}

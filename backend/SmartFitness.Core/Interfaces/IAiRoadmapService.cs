using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IAiRoadmapService
{
    Task<AiRoadmapDto> GenerateRoadmapAsync(
        Guid memberId,
        int daysPerWeek,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<AiRoadmapDto?> GetLatestRoadmapAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<AiRoadmapDto?> GetMemberLatestRoadmapAsync(
        Guid memberId,
        Guid requesterId,
        UserRole requesterRole,
        CancellationToken ct = default);

    Task<AiRoadmapQuotaDto> GetTodayQuotaAsync(
        Guid memberId,
        CancellationToken ct = default);
}

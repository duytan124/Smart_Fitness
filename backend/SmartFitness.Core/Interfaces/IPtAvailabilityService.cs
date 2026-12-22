using SmartFitness.Core.DTOs.Booking;

namespace SmartFitness.Core.Interfaces;

public interface IPtAvailabilityService
{
    Task<IReadOnlyList<PtWeeklyAvailabilityDto>> GetWeeklyAvailabilityAsync(
        Guid ptId,
        CancellationToken ct = default);

    Task<IReadOnlyList<PtWeeklyAvailabilityDto>> ReplaceWeeklyAvailabilityAsync(
        Guid ptId,
        ReplaceWeeklyAvailabilityRequest request,
        Guid actorId,
        string actorRole,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<PtBlockedSlotDto>> ListBlockedSlotsAsync(
        Guid ptId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        CancellationToken ct = default);

    Task<PtBlockedSlotDto> AddBlockedSlotAsync(
        Guid ptId,
        CreateBlockedSlotRequest request,
        Guid actorId,
        string actorRole,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task DeleteBlockedSlotAsync(
        Guid ptId,
        Guid slotId,
        Guid actorId,
        string actorRole,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtFreeSlotsResponse> GetFreeSlotsAsync(
        Guid ptId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default);
}

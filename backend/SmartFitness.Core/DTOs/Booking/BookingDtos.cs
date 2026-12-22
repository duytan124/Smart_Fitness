namespace SmartFitness.Core.DTOs.Booking;

public sealed record PtWeeklyAvailabilityItemRequest(
    int DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsActive = true);

public sealed record ReplaceWeeklyAvailabilityRequest(
    IReadOnlyList<PtWeeklyAvailabilityItemRequest> Items);

public sealed record PtWeeklyAvailabilityDto(
    Guid Id,
    Guid PtId,
    int DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateBlockedSlotRequest(
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    string? Reason);

public sealed record PtBlockedSlotDto(
    Guid Id,
    Guid PtId,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record FreeSlotDto(
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int DurationMinutes,
    DateOnly VietnamDate,
    string LocalStartTime,
    string LocalEndTime);

public sealed record PtFreeSlotsResponse(
    Guid PtId,
    string PtName,
    decimal SessionRateVnd,
    DateOnly FromDate,
    DateOnly ToDate,
    int FixedSessionMinutes,
    IReadOnlyList<FreeSlotDto> Slots);

public sealed record CreateBookingRequest(
    Guid PtId,
    DateTimeOffset StartAt);

public sealed record RejectBookingRequest(
    string? Reason);

public sealed record BookingStatusHistoryDto(
    Guid Id,
    string? FromStatus,
    string ToStatus,
    string ToStatusLabel,
    Guid? ActorId,
    string? Note,
    DateTimeOffset CreatedAt);

public sealed record PtBookingDto(
    Guid Id,
    Guid MemberId,
    string MemberName,
    Guid PtId,
    string PtName,
    Guid SubscriptionId,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int DurationMinutes,
    string Status,
    string StatusLabel,
    decimal SessionRateSnapshotVnd,
    bool HoldSessionActive,
    string? CancelReason,
    Guid? CancelledByUserId,
    DateTimeOffset? PtCompletedAt,
    DateTimeOffset? MemberConfirmDeadlineAt,
    string? DisputeReason,
    DateTimeOffset? DisputeDeadlineAt,
    string? AdminResolutionNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

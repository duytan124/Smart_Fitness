using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IPtBookingService
{
    Task<PtBookingDto> CreateBookingAsync(
        Guid memberId,
        CreateBookingRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> ApproveBookingAsync(
        Guid ptId,
        Guid bookingId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> RejectBookingAsync(
        Guid ptId,
        Guid bookingId,
        string? reason,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> CancelAsync(
        Guid actorId,
        UserRole role,
        Guid bookingId,
        string? reason,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> RescheduleAsync(
        Guid memberId,
        Guid bookingId,
        DateTimeOffset newStartAt,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> ReportMemberNoShowAsync(
        Guid ptId,
        Guid bookingId,
        string? note,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> PtCompleteAsync(
        Guid ptId,
        Guid bookingId,
        string? note,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> MemberConfirmAsync(
        Guid memberId,
        Guid bookingId,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> DisputeAsync(
        Guid memberId,
        Guid bookingId,
        string reason,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> ReportPtNoShowAsync(
        Guid memberId,
        Guid bookingId,
        string reason,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PtBookingDto> AdminResolveAsync(
        Guid adminId,
        Guid bookingId,
        AdminResolveBookingRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<PtBookingDto>> ListDisputedBookingsAsync(
        CancellationToken ct = default);

    Task<IReadOnlyList<PtBookingDto>> ListBookingsAsync(
        Guid viewerUserId,
        string viewerRole,
        string? status = null,
        Guid? ptId = null,
        Guid? memberId = null,
        CancellationToken ct = default);
}

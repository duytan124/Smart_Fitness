using SmartFitness.Core.DTOs.Booking;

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

    Task<IReadOnlyList<PtBookingDto>> ListBookingsAsync(
        Guid viewerUserId,
        string viewerRole,
        string? status = null,
        Guid? ptId = null,
        Guid? memberId = null,
        CancellationToken ct = default);
}

namespace SmartFitness.Core.DTOs.Booking;

public sealed record CancelBookingRequest(
    string? Reason);

public sealed record RescheduleBookingRequest(
    DateTimeOffset NewStartAt);

public sealed record BookingNoteRequest(
    string? Note);

public sealed record DisputeBookingRequest(
    string Reason);

public sealed record AdminResolveBookingRequest(
    string Outcome,
    bool RecordPtNoShowViolation,
    string Note);

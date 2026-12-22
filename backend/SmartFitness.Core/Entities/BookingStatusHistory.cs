using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class BookingStatusHistory
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public PtBookingStatus? FromStatus { get; set; }
    public PtBookingStatus ToStatus { get; set; }
    public Guid? ActorId { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public PtBooking? Booking { get; set; }
}

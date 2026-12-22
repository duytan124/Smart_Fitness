using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class PtBooking
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid PtId { get; set; }
    public Guid SubscriptionId { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public PtBookingStatus Status { get; set; } = PtBookingStatus.Pending;
    public decimal SessionRateSnapshotVnd { get; set; }
    public bool HoldSessionActive { get; set; }
    public string? CancelReason { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public DateTimeOffset? PtCompletedAt { get; set; }
    public DateTimeOffset? MemberConfirmDeadlineAt { get; set; }
    public string? DisputeReason { get; set; }
    public DateTimeOffset? DisputeDeadlineAt { get; set; }
    public string? AdminResolutionNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Member { get; set; }
    public User? Pt { get; set; }
    public Subscription? Subscription { get; set; }
}

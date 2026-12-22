using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class FreezeRecord
{
    public Guid Id { get; set; }
    public Guid SubscriptionId { get; set; }
    public Guid RequestedByUserId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public int ActualDays { get; set; }
    public string? Reason { get; set; }
    public FreezeStatus Status { get; set; } = FreezeStatus.Active;
    public DateTimeOffset? UnfrozenAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Subscription? Subscription { get; set; }
}

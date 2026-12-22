namespace SmartFitness.Core.Entities;

public class PtReassignment
{
    public Guid Id { get; set; }
    public Guid SubscriptionId { get; set; }
    public Guid OldPtId { get; set; }
    public Guid NewPtId { get; set; }
    public DateTimeOffset EffectiveAt { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Subscription? Subscription { get; set; }
}

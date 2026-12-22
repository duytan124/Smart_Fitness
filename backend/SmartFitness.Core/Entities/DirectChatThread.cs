namespace SmartFitness.Core.Entities;

public class DirectChatThread
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid PtId { get; set; }
    public Guid SubscriptionId { get; set; }
    public bool IsReadOnly { get; set; }
    public string? ReadOnlyReason { get; set; }
    public DateTimeOffset? LastMessageAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Member { get; set; }
    public User? Pt { get; set; }
    public Subscription? Subscription { get; set; }
}

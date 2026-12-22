namespace SmartFitness.Core.Entities;

public class PtBlockedSlot
{
    public Guid Id { get; set; }
    public Guid PtId { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public User? Pt { get; set; }
}

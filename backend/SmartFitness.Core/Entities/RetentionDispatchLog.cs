namespace SmartFitness.Core.Entities;

public class RetentionDispatchLog
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public DateTimeOffset DispatchedAt { get; set; }
    public string Channel { get; set; } = "InApp+Push";
    public Guid? ApprovedByUserId { get; set; }
    public string? Note { get; set; }

    public User? Member { get; set; }
}

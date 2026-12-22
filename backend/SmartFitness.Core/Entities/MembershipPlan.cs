namespace SmartFitness.Core.Entities;

public class MembershipPlan
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int DurationDays { get; set; }
    public int DurationMonths { get; set; }
    public decimal PriceVnd { get; set; }
    public bool IsDiscontinued { get; set; }
    public DateTimeOffset? DiscontinuedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

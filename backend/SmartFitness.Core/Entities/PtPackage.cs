namespace SmartFitness.Core.Entities;

public class PtPackage
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int TotalSessions { get; set; }
    public int ValidityDays { get; set; }
    public decimal PriceVnd { get; set; }
    public decimal? CommissionPercentOverride { get; set; }
    public bool IsDiscontinued { get; set; }
    public DateTimeOffset? DiscontinuedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

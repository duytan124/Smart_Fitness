namespace SmartFitness.Core.Entities;

public class AiRoadmapUsage
{
    public Guid MemberId { get; set; }
    public DateOnly UsageDate { get; set; }
    public int Count { get; set; }

    public User? Member { get; set; }
}

namespace SmartFitness.Core.Entities;

public class AiExtractUsage
{
    public Guid PtId { get; set; }
    public DateOnly UsageDate { get; set; }
    public int Count { get; set; }

    public User? Pt { get; set; }
}

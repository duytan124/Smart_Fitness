namespace SmartFitness.Core.Entities;

public class DailyWaterLog
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public DateOnly LogDate { get; set; }
    public int AmountMl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public User Member { get; set; } = null!;
}

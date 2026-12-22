namespace SmartFitness.Core.Entities;

public class PtWeeklyAvailability
{
    public Guid Id { get; set; }
    public Guid PtId { get; set; }
    /// <summary>0 = Chủ nhật .. 6 = Thứ bảy (khớp System.DayOfWeek).</summary>
    public int DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Pt { get; set; }
}

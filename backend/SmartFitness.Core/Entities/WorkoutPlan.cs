using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class WorkoutPlan
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid PtId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public WorkoutPlanSource Source { get; set; } = WorkoutPlanSource.PtManual;
    public WorkoutPlanStatus Status { get; set; } = WorkoutPlanStatus.Draft;
    public bool ReviewedByPt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Member { get; set; }
    public User? Pt { get; set; }
    public ICollection<WorkoutPlanItem> Items { get; set; } = [];
}

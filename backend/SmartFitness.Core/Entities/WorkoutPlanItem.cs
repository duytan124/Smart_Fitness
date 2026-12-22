namespace SmartFitness.Core.Entities;

public class WorkoutPlanItem
{
    public Guid Id { get; set; }
    public Guid PlanId { get; set; }
    public int DayIndex { get; set; }
    public int OrderIndex { get; set; }
    public Guid? ExerciseId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public int Sets { get; set; }
    public string Reps { get; set; } = string.Empty;
    public int RestSeconds { get; set; }
    public string? Note { get; set; }

    public WorkoutPlan? Plan { get; set; }
    public Exercise? Exercise { get; set; }
}

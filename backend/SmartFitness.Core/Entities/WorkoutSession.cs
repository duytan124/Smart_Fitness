namespace SmartFitness.Core.Entities;

public class WorkoutSession
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public Guid? PlanId { get; set; }
    public Guid? BookingId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateOnly VietnamDate { get; set; }
    public string? Note { get; set; }
    public string PlannedExercisesJson { get; set; } = "[]";
    public int PlannedExerciseCount { get; set; }
    public bool IsDailyPlanCompleted { get; set; }

    public User? Member { get; set; }
    public WorkoutPlan? Plan { get; set; }
    public PtBooking? Booking { get; set; }
    public ICollection<WorkoutSet> Sets { get; set; } = [];
}

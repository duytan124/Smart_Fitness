namespace SmartFitness.Core.Entities;

public class WorkoutSet
{
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public Guid ClientUuid { get; set; }
    public Guid ExerciseId { get; set; }
    public Guid? SubstitutedFromExerciseId { get; set; }
    public int SetNo { get; set; }
    public int Reps { get; set; }
    public decimal WeightKg { get; set; }
    public decimal? Rpe { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
    public DateTimeOffset SyncedAt { get; set; }

    public WorkoutSession? Session { get; set; }
    public Exercise? Exercise { get; set; }
    public Exercise? SubstitutedFromExercise { get; set; }
}

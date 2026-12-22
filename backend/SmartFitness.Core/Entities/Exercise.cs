using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class Exercise
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid? EquipmentId { get; set; }
    public MuscleGroup PrimaryMuscle { get; set; }
    public string SecondaryMusclesJson { get; set; } = "[]";
    public ExerciseDifficulty Difficulty { get; set; } = ExerciseDifficulty.Beginner;
    public string SetupGuide { get; set; } = string.Empty;
    public string? VideoUrl { get; set; }
    public string? ThumbnailUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public GymEquipment? Equipment { get; set; }
    public ICollection<ExerciseContraindication> Contraindications { get; set; } = [];
}

using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class MemberProfile
{
    public Guid UserId { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public Gender? Gender { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? WeightKg { get; set; }
    public ActivityLevel ActivityLevel { get; set; } = ActivityLevel.Sedentary;
    public FitnessGoal Goal { get; set; } = FitnessGoal.Maintain;
    public bool HasActiveInjuryAlert { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public User? User { get; set; }
}

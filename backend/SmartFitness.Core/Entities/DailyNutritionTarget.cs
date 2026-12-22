using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class DailyNutritionTarget
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public DateOnly TargetDate { get; set; }
    public bool IsTrainingDay { get; set; }
    public bool IsUnder18 { get; set; }
    public decimal Pal { get; set; }
    public FitnessGoal GoalSnapshot { get; set; }
    public decimal? TargetKcal { get; set; }
    public decimal? ProteinG { get; set; }
    public decimal? CarbG { get; set; }
    public decimal? FatG { get; set; }
    public int WaterMl { get; set; }
    public bool BmiAdjustedClampApplied { get; set; }
    public string FormulaVersion { get; set; } = string.Empty;
    public string SourcesJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; }

    public User? Member { get; set; }
}

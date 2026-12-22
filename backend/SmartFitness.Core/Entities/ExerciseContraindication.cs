namespace SmartFitness.Core.Entities;

public class ExerciseContraindication
{
    public Guid ExerciseId { get; set; }
    public string InjuryCode { get; set; } = string.Empty;

    public Exercise? Exercise { get; set; }
}

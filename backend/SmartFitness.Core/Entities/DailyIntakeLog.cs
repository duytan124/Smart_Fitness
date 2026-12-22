using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class DailyIntakeLog
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public DateOnly LogDate { get; set; }
    public MealType MealType { get; set; }
    public Guid FoodItemId { get; set; }
    public decimal Servings { get; set; }
    public decimal Kcal { get; set; }
    public decimal ProteinG { get; set; }
    public decimal CarbG { get; set; }
    public decimal FatG { get; set; }
    public DateTimeOffset LoggedAt { get; set; }

    public User? Member { get; set; }
    public FoodItem? FoodItem { get; set; }
}

namespace SmartFitness.Core.Entities;

public class FoodItem
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ServingUnit { get; set; } = string.Empty;
    public decimal Calories { get; set; }
    public decimal ProteinG { get; set; }
    public decimal CarbG { get; set; }
    public decimal FatG { get; set; }
    public string MealTagsJson { get; set; } = "[]";
    public bool IsSnackAllowed { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

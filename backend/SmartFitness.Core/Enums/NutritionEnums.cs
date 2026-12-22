namespace SmartFitness.Core.Enums;

public enum MealType
{
    Breakfast,
    Lunch,
    Dinner,
    Snack
}

public static class NutritionLabels
{
    public static string ToVietnameseLabel(this MealType mealType) => mealType switch
    {
        MealType.Breakfast => "Bữa sáng",
        MealType.Lunch => "Bữa trưa",
        MealType.Dinner => "Bữa tối",
        MealType.Snack => "Bữa phụ",
        _ => mealType.ToString()
    };

    public static string ToVietnameseLabel(this FitnessGoal goal) => goal switch
    {
        FitnessGoal.LoseFat => "Giảm mỡ",
        FitnessGoal.Maintain => "Duy trì vóc dáng",
        FitnessGoal.GainMuscle => "Tăng cơ",
        _ => goal.ToString()
    };

    public static bool TryParseMealType(string? raw, out MealType mealType)
    {
        mealType = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out mealType)
            && Enum.IsDefined(mealType);
    }
}

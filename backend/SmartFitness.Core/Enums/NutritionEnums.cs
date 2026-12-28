namespace SmartFitness.Core.Enums;

public enum MealType
{
    Breakfast,
    MorningSnack,
    Lunch,
    Snack,
    Dinner,
    EveningSnack
}

public static class NutritionLabels
{
    public static bool IsSnack(this MealType mealType) =>
        mealType is MealType.Snack or MealType.MorningSnack or MealType.EveningSnack;

    public static string ToVietnameseLabel(this MealType mealType) => mealType switch
    {
        MealType.Breakfast => "Bữa sáng",
        MealType.MorningSnack => "Phụ sáng",
        MealType.Lunch => "Bữa trưa",
        MealType.Dinner => "Bữa tối",
        MealType.Snack => "Bữa phụ",
        MealType.EveningSnack => "Phụ tối",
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

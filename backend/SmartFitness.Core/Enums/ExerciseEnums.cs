namespace SmartFitness.Core.Enums;

public enum MuscleGroup
{
    Chest,
    Back,
    Legs,
    Shoulders,
    Arms,
    Core,
    Cardio,
    FullBody
}

public enum ExerciseDifficulty
{
    Beginner,
    Intermediate,
    Advanced
}

public static class ExerciseLabels
{
    public static string ToVietnameseLabel(this MuscleGroup muscleGroup) => muscleGroup switch
    {
        MuscleGroup.Chest => "Ngực",
        MuscleGroup.Back => "Lưng",
        MuscleGroup.Legs => "Chân",
        MuscleGroup.Shoulders => "Vai",
        MuscleGroup.Arms => "Tay",
        MuscleGroup.Core => "Cơ bụng / Core",
        MuscleGroup.Cardio => "Cardio / Tim mạch",
        MuscleGroup.FullBody => "Toàn thân",
        _ => muscleGroup.ToString()
    };

    public static string ToVietnameseLabel(this ExerciseDifficulty difficulty) => difficulty switch
    {
        ExerciseDifficulty.Beginner => "Cơ bản",
        ExerciseDifficulty.Intermediate => "Trung cấp",
        ExerciseDifficulty.Advanced => "Nâng cao",
        _ => difficulty.ToString()
    };

    public static bool TryParseMuscleGroup(string? raw, out MuscleGroup muscleGroup)
    {
        muscleGroup = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out muscleGroup)
            && Enum.IsDefined(muscleGroup);
    }

    public static bool TryParseDifficulty(string? raw, out ExerciseDifficulty difficulty)
    {
        difficulty = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out difficulty)
            && Enum.IsDefined(difficulty);
    }
}

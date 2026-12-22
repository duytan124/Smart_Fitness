using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Bộ sinh lộ trình mẫu tất định (Fallback khi không có khóa Gemini hoặc dịch vụ AI lỗi/quá tải).
/// Tuyệt đối chỉ dùng bài tập và thực phẩm trong danh sách đã qua tiền lọc an toàn (BR-01, BR-02, X-05),
/// và ẩn toàn bộ chỉ số Calo/Macro khi hội viên dưới 18 tuổi (BR-06, X-07).
/// </summary>
public static class TemplateRoadmapGenerator
{
    private const int MaxExercisesPerDay = 4;

    private sealed record DaySplitTemplate(string Focus, MuscleGroup[] Groups);

    private static readonly DaySplitTemplate[] Split3Days =
    [
        new("Thân trên (Ngực, Vai & Tay)", [MuscleGroup.Chest, MuscleGroup.Shoulders, MuscleGroup.Arms]),
        new("Lưng & Cơ lõi", [MuscleGroup.Back, MuscleGroup.Core]),
        new("Thân dưới & Thể lực", [MuscleGroup.Legs, MuscleGroup.FullBody, MuscleGroup.Cardio])
    ];

    private static readonly DaySplitTemplate[] Split4Days =
    [
        new("Ngực & Tay", [MuscleGroup.Chest, MuscleGroup.Arms]),
        new("Thân dưới (Chân)", [MuscleGroup.Legs]),
        new("Lưng & Vai", [MuscleGroup.Back, MuscleGroup.Shoulders]),
        new("Cơ lõi & Toàn thân", [MuscleGroup.Core, MuscleGroup.FullBody, MuscleGroup.Cardio])
    ];

    private static readonly DaySplitTemplate[] Split5Days =
    [
        new("Ngực", [MuscleGroup.Chest]),
        new("Lưng", [MuscleGroup.Back]),
        new("Chân", [MuscleGroup.Legs]),
        new("Vai & Tay", [MuscleGroup.Shoulders, MuscleGroup.Arms]),
        new("Cơ lõi & Thể lực", [MuscleGroup.Core, MuscleGroup.FullBody, MuscleGroup.Cardio])
    ];

    public static AiRoadmapPayloadDto Generate(
        int daysPerWeek,
        FitnessGoal goal,
        bool isUnder18,
        decimal? targetKcal,
        decimal? proteinG,
        decimal? carbG,
        decimal? fatG,
        IReadOnlyList<SafeExerciseCandidate> safeExercises,
        IReadOnlyList<SafeFoodCandidate> safeFoods)
    {
        var clampedDays = Math.Clamp(daysPerWeek, 3, 5);
        var splits = clampedDays switch
        {
            4 => Split4Days,
            5 => Split5Days,
            _ => Split3Days
        };

        var (sets, reps, restSeconds) = goal switch
        {
            FitnessGoal.LoseFat => (3, "12-15", 45),
            FitnessGoal.GainMuscle => (4, "8-12", 75),
            _ => (3, "10-12", 60)
        };

        var grouped = safeExercises
            .GroupBy(e => e.PrimaryMuscle)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList());

        var usedIds = new HashSet<Guid>();
        var workoutDays = new List<AiRoadmapWorkoutDayDto>(splits.Length);

        for (var i = 0; i < splits.Length; i++)
        {
            var split = splits[i];
            var dayPicks = new List<SafeExerciseCandidate>();

            foreach (var group in split.Groups)
            {
                if (!grouped.TryGetValue(group, out var candidates))
                {
                    continue;
                }

                foreach (var candidate in candidates)
                {
                    if (dayPicks.Count >= MaxExercisesPerDay)
                    {
                        break;
                    }

                    if (usedIds.Add(candidate.Id))
                    {
                        dayPicks.Add(candidate);
                    }
                }
            }

            if (dayPicks.Count == 0)
            {
                foreach (var fallback in safeExercises.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if (dayPicks.Count >= Math.Min(3, MaxExercisesPerDay))
                    {
                        break;
                    }

                    if (usedIds.Add(fallback.Id))
                    {
                        dayPicks.Add(fallback);
                    }
                }
            }

            if (dayPicks.Count == 0)
            {
                continue;
            }

            var exerciseDtos = dayPicks
                .Select(ex => new AiRoadmapExerciseDto(
                    ExerciseId: ex.Id,
                    ExerciseName: ex.Name,
                    PrimaryMuscle: ex.PrimaryMuscle.ToString(),
                    PrimaryMuscleLabel: ex.PrimaryMuscle.ToVietnameseLabel(),
                    Sets: sets,
                    Reps: reps,
                    RestSeconds: restSeconds,
                    Note: ex.EquipmentName is not null
                        ? $"Thiết bị đang sẵn sàng: {ex.EquipmentName}."
                        : "Bài tập không cần máy hoặc dùng dụng cụ tự do."))
                .ToList();

            workoutDays.Add(new AiRoadmapWorkoutDayDto(
                DayIndex: i + 1,
                Focus: split.Focus,
                Exercises: exerciseDtos));
        }

        var mealSuggestions = BuildMealSuggestions(safeFoods, isUnder18);

        decimal? safeTargetKcal = isUnder18 ? null : targetKcal;
        decimal? safeProteinG = isUnder18 ? null : proteinG;
        decimal? safeCarbG = isUnder18 ? null : carbG;
        decimal? safeFatG = isUnder18 ? null : fatG;

        var summary = BuildSummary(
            clampedDays,
            goal,
            isUnder18,
            safeTargetKcal,
            safeProteinG,
            safeCarbG,
            safeFatG,
            workoutDays.Count);

        return new AiRoadmapPayloadDto(
            Summary: summary,
            TargetKcal: safeTargetKcal,
            ProteinG: safeProteinG,
            CarbG: safeCarbG,
            FatG: safeFatG,
            WorkoutDays: workoutDays,
            MealSuggestions: mealSuggestions);
    }

    private static List<AiRoadmapMealSuggestionDto> BuildMealSuggestions(
        IReadOnlyList<SafeFoodCandidate> safeFoods,
        bool isUnder18)
    {
        if (safeFoods.Count == 0)
        {
            return [];
        }

        var ordered = safeFoods.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var mainCandidates = ordered.Where(f => !f.IsSnackAllowed).ToList();
        if (mainCandidates.Count == 0)
        {
            mainCandidates = ordered;
        }

        var snackCandidates = ordered.Where(f => f.IsSnackAllowed).ToList();
        var usedMealFoodIds = new HashSet<Guid>();
        var suggestions = new List<AiRoadmapMealSuggestionDto>();

        var mainMealTypes = new[] { MealType.Breakfast, MealType.Lunch, MealType.Dinner };
        foreach (var mealType in mainMealTypes)
        {
            var pick = mainCandidates.FirstOrDefault(f => !usedMealFoodIds.Contains(f.Id))
                ?? mainCandidates.FirstOrDefault();
            if (pick is null)
            {
                continue;
            }

            usedMealFoodIds.Add(pick.Id);
            suggestions.Add(new AiRoadmapMealSuggestionDto(
                MealType: mealType.ToString(),
                MealTypeLabel: mealType.ToVietnameseLabel(),
                FoodId: pick.Id,
                FoodName: pick.Name,
                ServingUnit: pick.ServingUnit,
                Servings: 1m,
                Note: isUnder18
                    ? "Khẩu phần gợi ý cân bằng, điều chỉnh theo cảm giác no và hướng dẫn gia đình/bác sĩ."
                    : "Khẩu phần gợi ý theo thực phẩm có sẵn trong danh mục."));
        }

        var snackPick = snackCandidates.FirstOrDefault();
        if (snackPick is not null)
        {
            suggestions.Add(new AiRoadmapMealSuggestionDto(
                MealType: MealType.Snack.ToString(),
                MealTypeLabel: MealType.Snack.ToVietnameseLabel(),
                FoodId: snackPick.Id,
                FoodName: snackPick.Name,
                ServingUnit: snackPick.ServingUnit,
                Servings: 1m,
                Note: "Món phụ sẵn có phù hợp giữa các bữa chính."));
        }

        return suggestions;
    }

    private static string BuildSummary(
        int daysPerWeek,
        FitnessGoal goal,
        bool isUnder18,
        decimal? targetKcal,
        decimal? proteinG,
        decimal? carbG,
        decimal? fatG,
        int generatedDayCount)
    {
        if (generatedDayCount == 0)
        {
            return "Hiện chưa có bài tập phù hợp sau khi lọc theo tình trạng chấn thương và thiết bị sẵn sàng. Vui lòng trao đổi trực tiếp với Huấn luyện viên (PT) để được thiết kế buổi tập an toàn.";
        }

        if (isUnder18)
        {
            return $"Lộ trình mẫu tham khảo {generatedDayCount}/{daysPerWeek} buổi/tuần hướng đến mục tiêu {goal.ToVietnameseLabel()}, chỉ sử dụng các bài tập và thiết bị an toàn. Do hội viên dưới 18 tuổi (BR-06), hệ thống ẩn định mức năng lượng và chất dinh dưỡng tự động — hãy tham khảo phụ huynh hoặc chuyên gia dinh dưỡng nhi khoa.";
        }

        if (targetKcal.HasValue && proteinG.HasValue && carbG.HasValue && fatG.HasValue)
        {
            return $"Lộ trình mẫu tham khảo {generatedDayCount}/{daysPerWeek} buổi/tuần hướng đến mục tiêu {goal.ToVietnameseLabel()}, định hướng khoảng {targetKcal.Value:0} kcal/ngày (Đạm {proteinG.Value:0}g · Carb {carbG.Value:0}g · Béo {fatG.Value:0}g).";
        }

        return $"Lộ trình mẫu tham khảo {generatedDayCount}/{daysPerWeek} buổi/tuần hướng đến mục tiêu {goal.ToVietnameseLabel()}. Hãy cập nhật đủ hồ sơ thể trạng để xem thêm định mức năng lượng khoa học tất định.";
    }
}

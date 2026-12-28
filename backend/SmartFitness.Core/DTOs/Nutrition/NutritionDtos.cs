namespace SmartFitness.Core.DTOs.Nutrition;

public sealed record NutritionSourceDto(
    int Order,
    string Code,
    string Title,
    string Reference);

public sealed record DailyNutritionTargetDto(
    Guid Id,
    Guid MemberId,
    DateOnly TargetDate,
    bool IsToday,
    bool IsTrainingDay,
    bool IsUnder18,
    decimal Pal,
    string GoalSnapshot,
    string GoalSnapshotLabel,
    decimal? TargetKcal,
    decimal? ProteinG,
    decimal? CarbG,
    decimal? FatG,
    int WaterMl,
    bool BmiAdjustedClampApplied,
    string FormulaVersion,
    IReadOnlyList<NutritionSourceDto> Sources,
    string WeeklyActivityNoteVi,
    string GuidanceVi,
    DateTimeOffset CreatedAt);

public sealed record UpdateDayTypeRequest(
    bool IsTrainingDay,
    DateOnly? Date = null);

public sealed record LogIntakeRequest(
    DateOnly? LogDate,
    string MealType,
    Guid FoodItemId,
    decimal Servings);

public sealed record UpdateIntakeRequest(
    Guid? FoodItemId = null,
    decimal? Servings = null);

public sealed record DailyIntakeLogDto(
    Guid Id,
    Guid MemberId,
    DateOnly LogDate,
    string MealType,
    string MealTypeLabel,
    Guid FoodItemId,
    string FoodCode,
    string FoodName,
    string ServingUnit,
    bool IsSnackAllowed,
    decimal Servings,
    decimal Kcal,
    decimal ProteinG,
    decimal CarbG,
    decimal FatG,
    DateTimeOffset LoggedAt,
    string? FoodImageUrl = null);

public sealed record DailyIntakeTotalsDto(
    decimal TotalKcal,
    decimal TotalProteinG,
    decimal TotalCarbG,
    decimal TotalFatG);

public sealed record DailyIntakePercentagesDto(
    decimal? KcalPercent,
    decimal? ProteinPercent,
    decimal? CarbPercent,
    decimal? FatPercent);

public sealed record DailyNutritionSummaryDto(
    DateOnly Date,
    bool IsToday,
    bool IsProfileComplete,
    string? PromptMessageVi,
    DailyNutritionTargetDto? Target,
    IReadOnlyList<DailyIntakeLogDto> IntakeLogs,
    DailyIntakeTotalsDto Totals,
    DailyIntakePercentagesDto Percentages);

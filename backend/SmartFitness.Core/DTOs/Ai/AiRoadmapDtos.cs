using SmartFitness.Core.Enums;

namespace SmartFitness.Core.DTOs.Ai;

public sealed record SafeExerciseCandidate(
    Guid Id,
    string Code,
    string Name,
    MuscleGroup PrimaryMuscle,
    ExerciseDifficulty Difficulty,
    string? EquipmentName);

public sealed record SafeFoodCandidate(
    Guid Id,
    string Code,
    string Name,
    string ServingUnit,
    decimal Calories,
    decimal ProteinG,
    decimal CarbG,
    decimal FatG,
    bool IsSnackAllowed);

public sealed record AiSafeExerciseProxyItem(
    string Id,
    string Code,
    string Name,
    string PrimaryMuscle,
    string Difficulty);

public sealed record AiSafeFoodProxyItem(
    string Id,
    string Code,
    string Name,
    string ServingUnit,
    decimal Calories,
    decimal ProteinG,
    decimal CarbG,
    decimal FatG,
    bool IsSnackAllowed);

/// <summary>
/// Payload gửi sang ai-service/Gemini — TUYỆT ĐỐI 0% PII (không họ tên, email, SĐT, MemberId, UserId, hóa đơn).
/// </summary>
public sealed record AiRoadmapProxyRequest(
    int? AgeYears,
    string? Gender,
    decimal? Bmi,
    decimal? TdeeKcal,
    bool IsUnder18,
    string Goal,
    string ActivityLevel,
    int DaysPerWeek,
    IReadOnlyList<AiSafeExerciseProxyItem> SafeExercises,
    IReadOnlyList<AiSafeFoodProxyItem> SafeFoods,
    string? GeminiApiKey,
    string GeminiModel);

public sealed record AiRoadmapRawExerciseItem(
    string ExerciseId,
    int Sets,
    string Reps,
    int RestSeconds,
    string? Note);

public sealed record AiRoadmapRawWorkoutDay(
    int DayIndex,
    string Focus,
    IReadOnlyList<AiRoadmapRawExerciseItem> Exercises);

public sealed record AiRoadmapRawMealSuggestion(
    string MealType,
    string FoodId,
    decimal Servings,
    string? Note);

public sealed record AiRoadmapRawPayload(
    string Summary,
    IReadOnlyList<AiRoadmapRawWorkoutDay> WorkoutDays,
    IReadOnlyList<AiRoadmapRawMealSuggestion> MealSuggestions);

public sealed record AiRoadmapClientResult(
    bool Success,
    int StatusCode,
    AiRoadmapRawPayload? Payload,
    string? Error);

public sealed record AiRoadmapExerciseDto(
    Guid ExerciseId,
    string ExerciseName,
    string PrimaryMuscle,
    string PrimaryMuscleLabel,
    int Sets,
    string Reps,
    int RestSeconds,
    string? Note);

public sealed record AiRoadmapWorkoutDayDto(
    int DayIndex,
    string Focus,
    IReadOnlyList<AiRoadmapExerciseDto> Exercises);

public sealed record AiRoadmapMealSuggestionDto(
    string MealType,
    string MealTypeLabel,
    Guid FoodId,
    string FoodName,
    string ServingUnit,
    decimal Servings,
    string? Note);

public sealed record AiRoadmapPayloadDto(
    string Summary,
    decimal? TargetKcal,
    decimal? ProteinG,
    decimal? CarbG,
    decimal? FatG,
    IReadOnlyList<AiRoadmapWorkoutDayDto> WorkoutDays,
    IReadOnlyList<AiRoadmapMealSuggestionDto> MealSuggestions);

public sealed record AiRoadmapDto(
    Guid Id,
    Guid MemberId,
    string GeneratedSource,
    string GeneratedSourceLabel,
    bool IsUnder18,
    int DaysPerWeek,
    AiRoadmapPayloadDto Payload,
    string DisclaimerVi,
    string AiDisclosureVi,
    string EscalationHintVi,
    int DroppedUnsafeExerciseCount,
    DateTimeOffset CreatedAt);

public sealed record AiRoadmapQuotaDto(
    DateOnly UsageDate,
    int DailyLimit,
    int UsedToday,
    int RemainingToday);

public sealed record GenerateAiRoadmapRequest(int DaysPerWeek = 3);

public sealed record AiApiKeyDto(
    Guid Id,
    string Provider,
    string Label,
    string KeyHint,
    string Status,
    string StatusLabel,
    DateTimeOffset? CooldownUntil,
    DateTimeOffset? LastUsedAt,
    int FailureCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AddAiApiKeyRequest(
    string Provider,
    string Label,
    string ApiKey);

public sealed record AcquiredAiKey(
    Guid Id,
    string Provider,
    string DecryptedApiKey);

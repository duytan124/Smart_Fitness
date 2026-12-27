namespace SmartFitness.Core.DTOs.Workout;

public sealed record AiExtractCatalogItem(
    Guid Id,
    string Name,
    string Code);

public sealed record AiExtractedWorkoutItemDto(
    int DayIndex,
    int OrderIndex,
    string RawName,
    int Sets,
    string Reps,
    int RestSeconds,
    string? Note,
    Guid? MatchedExerciseId,
    string? MatchedExerciseName,
    double Confidence);

public sealed record AiExtractResponseDto(
    string Filename,
    int TotalItems,
    int DailyLimit,
    int UsedQuotaToday,
    int RemainingQuotaToday,
    IReadOnlyList<AiExtractedWorkoutItemDto> Items);

public sealed record WorkoutQuotaDto(
    DateOnly UsageDate,
    int DailyLimit,
    int UsedToday,
    int RemainingToday);

public sealed record WorkoutMemberOptionDto(
    Guid Id,
    string FullName,
    bool HasActiveInjuryAlert,
    IReadOnlyList<string>? ActiveInjuryLabels = null);

public sealed record WorkoutPlanItemInput(
    int DayIndex,
    int OrderIndex,
    Guid? ExerciseId,
    string DisplayName,
    int Sets,
    string Reps,
    int RestSeconds,
    string? Note);

public sealed record WorkoutPlanItemDto(
    Guid Id,
    int DayIndex,
    int OrderIndex,
    Guid? ExerciseId,
    string? ExerciseCode,
    string? ExerciseName,
    string DisplayName,
    int Sets,
    string Reps,
    int RestSeconds,
    string? Note);

public sealed record WorkoutPlanDto(
    Guid Id,
    Guid MemberId,
    string MemberName,
    Guid PtId,
    string PtName,
    string Title,
    string? Description,
    string Source,
    string SourceLabel,
    string Status,
    string StatusLabel,
    bool ReviewedByPt,
    DateTimeOffset? ReviewedAt,
    bool IsActive,
    bool HasActiveInjuryAlert,
    IReadOnlyList<string> ActiveInjuryLabels,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<WorkoutPlanItemDto> Items);

public sealed record CreateWorkoutPlanRequest(
    Guid MemberId,
    string Title,
    string? Description,
    string Source,
    bool Publish,
    bool ReviewedByPt,
    IReadOnlyList<WorkoutPlanItemInput> Items);

public sealed record UpdateWorkoutPlanRequest(
    string Title,
    string? Description,
    bool? ReviewedByPt,
    IReadOnlyList<WorkoutPlanItemInput> Items);

public sealed record PublishWorkoutPlanRequest(
    bool ReviewedByPt);

public sealed record MemberActiveWorkoutPlanResponse(
    WorkoutPlanDto? ActivePlan,
    bool HasActiveInjuryAlert,
    IReadOnlyList<string> ActiveInjuryLabels,
    string PrimarySourceNote);

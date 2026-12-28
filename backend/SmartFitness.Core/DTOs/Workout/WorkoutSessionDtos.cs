using SmartFitness.Core.Rules;

namespace SmartFitness.Core.DTOs.Workout;

public sealed record PlannedExerciseTargetInput(
    Guid ExerciseId,
    int TargetSets);

public sealed record StartWorkoutSessionRequest(
    Guid? PlanId,
    Guid? BookingId,
    string? Note,
    int? DayIndex = null,
    IReadOnlyList<PlannedExerciseTargetInput>? PlannedExercises = null);

public sealed record FinishWorkoutSessionRequest(
    string? Note);

public sealed record RestTimerRequest(
    int RestSeconds);

public sealed record RestTimerResponse(
    DateTimeOffset ServerNowUtc,
    DateTimeOffset EndTimeUtc,
    int RestSeconds);

public sealed record WorkoutSetSyncItem(
    Guid ClientUuid,
    Guid ExerciseId,
    Guid? SubstitutedFromExerciseId,
    int SetNo,
    int Reps,
    decimal WeightKg,
    decimal? Rpe,
    string? Note,
    DateTimeOffset CompletedAt,
    bool ForceOverwrite);

public sealed record SyncWorkoutSetsRequest(
    IReadOnlyList<WorkoutSetSyncItem> Sets);

public sealed record WorkoutSetDto(
    Guid Id,
    Guid SessionId,
    Guid ClientUuid,
    Guid ExerciseId,
    string ExerciseName,
    Guid? SubstitutedFromExerciseId,
    string? SubstitutedFromExerciseName,
    int SetNo,
    int Reps,
    decimal WeightKg,
    decimal? Rpe,
    string? Note,
    DateTimeOffset CompletedAt,
    DateTimeOffset SyncedAt);

public sealed record WorkoutSetSyncResultItem(
    Guid ClientUuid,
    string Status,
    string? Message,
    WorkoutSetDto? ServerSet);

public sealed record SyncWorkoutSetsResponse(
    Guid SessionId,
    DateTimeOffset ServerNowUtc,
    int CreatedCount,
    int DuplicateSkippedCount,
    int UpdatedCount,
    int ConflictCount,
    IReadOnlyList<WorkoutSetSyncResultItem> Results);

public sealed record WorkoutSessionDto(
    Guid Id,
    Guid MemberId,
    Guid? PlanId,
    string? PlanTitle,
    Guid? BookingId,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    DateOnly VietnamDate,
    string? Note,
    bool IsUnlimitedDuration,
    IReadOnlyList<WorkoutSetDto> Sets,
    int PlannedExerciseCount = 0,
    int CompletedExerciseCount = 0,
    bool IsDailyPlanCompleted = false);

public sealed record SafeAlternativeExerciseDto(
    Guid Id,
    string Code,
    string Name,
    string PrimaryMuscle,
    string PrimaryMuscleLabel,
    string Difficulty,
    string DifficultyLabel,
    string SetupGuide,
    string? VideoUrl,
    string? ThumbnailUrl,
    Guid? EquipmentId,
    string? EquipmentCode,
    string? EquipmentName,
    string? EquipmentStatus,
    string? EquipmentStatusLabel);

public sealed record SafeAlternativesResponse(
    Guid SourceExerciseId,
    string SourceExerciseName,
    string PrimaryMuscle,
    string PrimaryMuscleLabel,
    IReadOnlyList<string> ExcludedInjuryLabels,
    bool OriginalPlanUnchanged,
    IReadOnlyList<SafeAlternativeExerciseDto> Alternatives);

public sealed record ExerciseProgressPointDto(
    DateOnly VietnamDate,
    decimal MaxWeightKg,
    decimal TotalVolumeKg,
    int TotalSets,
    int TotalReps);

public sealed record ExerciseProgressSummaryDto(
    Guid ExerciseId,
    string ExerciseCode,
    string ExerciseName,
    string PrimaryMuscleLabel,
    decimal BestWeightKg,
    decimal BestVolumeKg,
    int TotalSetsLogged,
    IReadOnlyList<ExerciseProgressPointDto> Points);

public sealed record RecentWorkoutSessionSummaryDto(
    Guid Id,
    DateOnly VietnamDate,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    Guid? PlanId,
    string? PlanTitle,
    int SetCount,
    decimal TotalVolumeKg,
    string? Note,
    int PlannedExerciseCount = 0,
    int CompletedExerciseCount = 0,
    bool IsDailyPlanCompleted = false);

public sealed record MemberProgressResponse(
    Guid MemberId,
    string MemberName,
    DateOnly TodayVietnam,
    StreakResult Streak,
    IReadOnlyList<RecentWorkoutSessionSummaryDto> RecentSessions,
    IReadOnlyList<ExerciseProgressSummaryDto> ExerciseProgress);

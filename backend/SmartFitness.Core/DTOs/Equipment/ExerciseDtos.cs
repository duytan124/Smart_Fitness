namespace SmartFitness.Core.DTOs.Equipment;

public sealed record ExerciseContraindicationDto(
    string Code,
    string LabelVi);

public sealed record ExerciseDto(
    Guid Id,
    string Code,
    string Name,
    Guid? EquipmentId,
    string? EquipmentCode,
    string? EquipmentName,
    string? EquipmentStatus,
    string? EquipmentStatusLabel,
    string PrimaryMuscle,
    string PrimaryMuscleLabel,
    IReadOnlyList<string> SecondaryMuscles,
    string Difficulty,
    string DifficultyLabel,
    string SetupGuide,
    string? VideoUrl,
    string? ThumbnailUrl,
    bool IsActive,
    IReadOnlyList<ExerciseContraindicationDto> Contraindications,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record EquipmentExerciseItemDto(
    Guid Id,
    string Code,
    string Name,
    string PrimaryMuscle,
    string PrimaryMuscleLabel,
    IReadOnlyList<string> SecondaryMuscles,
    string Difficulty,
    string DifficultyLabel,
    string SetupGuide,
    string? VideoUrl,
    string? ThumbnailUrl,
    IReadOnlyList<ExerciseContraindicationDto> Contraindications,
    bool HasInjuryWarning,
    IReadOnlyList<ExerciseContraindicationDto> MatchedInjuries,
    bool EquipmentUnavailable);

public sealed record EquipmentExercisesResponseDto(
    EquipmentLookupDto Equipment,
    bool IsDecommissioned,
    bool EquipmentUnavailable,
    string? WarningMessage,
    IReadOnlyList<EquipmentExerciseItemDto> Exercises);

public sealed record CreateExerciseRequest(
    string Code,
    string Name,
    Guid? EquipmentId,
    string PrimaryMuscle,
    IReadOnlyList<string>? SecondaryMuscles,
    string Difficulty,
    string SetupGuide,
    string? VideoUrl = null,
    string? ThumbnailUrl = null,
    IReadOnlyList<string>? ContraindicationCodes = null,
    bool IsActive = true);

public sealed record UpdateExerciseRequest(
    string? Name = null,
    Guid? EquipmentId = null,
    bool ClearEquipment = false,
    string? PrimaryMuscle = null,
    IReadOnlyList<string>? SecondaryMuscles = null,
    string? Difficulty = null,
    string? SetupGuide = null,
    string? VideoUrl = null,
    string? ThumbnailUrl = null,
    bool? IsActive = null,
    IReadOnlyList<string>? ContraindicationCodes = null);

public sealed record FoodItemDto(
    Guid Id,
    string Code,
    string Name,
    string ServingUnit,
    decimal Calories,
    decimal ProteinG,
    decimal CarbG,
    decimal FatG,
    IReadOnlyList<string> MealTags,
    bool IsSnackAllowed,
    bool IsActive,
    DateTimeOffset CreatedAt,
    string? ImageUrl = null);

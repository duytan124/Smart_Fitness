using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IExerciseLibraryService
{
    Task<IReadOnlyList<ExerciseDto>> ListExercisesAsync(
        MuscleGroup? primaryMuscle = null,
        Guid? equipmentId = null,
        string? search = null,
        bool includeInactive = false,
        CancellationToken ct = default);

    Task<ExerciseDto> CreateExerciseAsync(
        Guid actorId,
        CreateExerciseRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<ExerciseDto> UpdateExerciseAsync(
        Guid actorId,
        Guid id,
        UpdateExerciseRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<ExerciseDto> UploadExerciseVideoAsync(
        Guid actorId,
        Guid exerciseId,
        string fileName,
        long fileSize,
        Stream content,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<EquipmentExercisesResponseDto> GetExercisesByEquipmentCodeAsync(
        string code,
        Guid? memberId = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<FoodItemDto>> ListFoodItemsAsync(
        bool? snackOnly = null,
        string? search = null,
        CancellationToken ct = default);
}

using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IWorkoutPlanService
{
    Task<AiExtractResponseDto> ExtractDraftFromFileAsync(
        Guid ptId,
        string fileName,
        long fileSize,
        Stream content,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<WorkoutQuotaDto> GetTodayExtractQuotaAsync(
        Guid ptId,
        CancellationToken ct = default);

    Task<IReadOnlyList<WorkoutMemberOptionDto>> ListAvailableMembersAsync(
        Guid actorId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<IReadOnlyList<WorkoutPlanDto>> ListPlansAsync(
        Guid actorId,
        bool isAdmin,
        Guid? memberId = null,
        CancellationToken ct = default);

    Task<WorkoutPlanDto> GetPlanByIdAsync(
        Guid actorId,
        UserRole actorRole,
        Guid planId,
        CancellationToken ct = default);

    Task<WorkoutPlanDto> CreatePlanAsync(
        Guid ptId,
        bool isAdmin,
        CreateWorkoutPlanRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<WorkoutPlanDto> UpdatePlanAsync(
        Guid actorId,
        bool isAdmin,
        Guid planId,
        UpdateWorkoutPlanRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<WorkoutPlanDto> PublishPlanAsync(
        Guid actorId,
        bool isAdmin,
        Guid planId,
        bool reviewedByPt,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<MemberActiveWorkoutPlanResponse> GetMemberActivePlanAsync(
        Guid memberId,
        CancellationToken ct = default);
}

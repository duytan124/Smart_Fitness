using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IWorkoutSessionService
{
    Task<WorkoutSessionDto> StartSessionAsync(
        Guid memberId,
        StartWorkoutSessionRequest req,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<WorkoutSessionDto> FinishSessionAsync(
        Guid memberId,
        Guid sessionId,
        string? note,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<RestTimerResponse> StartRestTimerAsync(
        Guid memberId,
        Guid sessionId,
        int restSeconds,
        CancellationToken ct = default);

    Task<WorkoutSessionDto> GetSessionByIdAsync(
        Guid memberId,
        Guid sessionId,
        CancellationToken ct = default);

    Task<SyncWorkoutSetsResponse> SyncSetsBatchAsync(
        Guid memberId,
        Guid sessionId,
        SyncWorkoutSetsRequest req,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<SafeAlternativesResponse> GetSafeAlternativesAsync(
        Guid exerciseId,
        Guid memberId,
        CancellationToken ct = default);

    Task<MemberProgressResponse> GetMemberProgressAsync(
        Guid memberId,
        Guid requesterId,
        UserRole role,
        CancellationToken ct = default);
}

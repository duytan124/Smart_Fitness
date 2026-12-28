using SmartFitness.Core.DTOs.Nutrition;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface INutritionService
{
    Task<DailyNutritionTargetDto> GetOrCreateDailyTargetAsync(
        Guid memberId,
        DateOnly date,
        bool? isTrainingDayOverride,
        string? ipAddress,
        CancellationToken ct = default);

    Task<DailyNutritionTargetDto> UpdateTodayDayTypeAsync(
        Guid memberId,
        UpdateDayTypeRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<DailyIntakeLogDto> LogIntakeAsync(
        Guid memberId,
        LogIntakeRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<DailyIntakeLogDto> UpdateIntakeAsync(
        Guid memberId,
        Guid logId,
        UpdateIntakeRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task DeleteIntakeAsync(
        Guid memberId,
        Guid logId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<DailyNutritionSummaryDto> GetDailySummaryAsync(
        Guid memberId,
        DateOnly date,
        CancellationToken ct = default);

    Task<DailyNutritionSummaryDto> GetMemberDailySummaryAsync(
        Guid memberId,
        DateOnly date,
        Guid requesterId,
        UserRole requesterRole,
        CancellationToken ct = default);
}

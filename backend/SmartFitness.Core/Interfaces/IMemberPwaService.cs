using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.DTOs.Pwa;

namespace SmartFitness.Core.Interfaces;

public interface IMemberPwaService
{
    Task<DailyWaterSummaryDto> GetWaterSummaryAsync(
        Guid memberId,
        DateOnly? date = null,
        CancellationToken ct = default);

    Task<DailyWaterSummaryDto> AddWaterAsync(
        Guid memberId,
        AddWaterIntakeRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<DailyWaterSummaryDto> UndoLastWaterAsync(
        Guid memberId,
        DateOnly? date = null,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<WaterReminderSettingsDto> GetWaterReminderAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<WaterReminderSettingsDto> UpdateWaterReminderAsync(
        Guid memberId,
        UpdateWaterReminderRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<NotificationDto> DispatchWaterReminderNowAsync(
        Guid memberId,
        CancellationToken ct = default);

    Task<MealPhotoUploadResultDto> UploadMealPhotoAsync(
        Guid memberId,
        string fileName,
        long fileSize,
        Stream content,
        string? mealType = null,
        DateOnly? logDate = null,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<StravaStatusDto> GetStravaStatusAsync(
        Guid memberId,
        CancellationToken ct = default);

    StravaAuthorizeUrlDto BuildStravaAuthorizeUrl(
        Guid memberId,
        string redirectUri);

    Task<StravaStatusDto> ExchangeStravaCodeAsync(
        Guid memberId,
        StravaExchangeRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<StravaStatusDto> DisconnectStravaAsync(
        Guid memberId,
        string? ipAddress = null,
        CancellationToken ct = default);
}

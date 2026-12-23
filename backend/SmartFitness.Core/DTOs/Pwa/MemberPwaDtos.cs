namespace SmartFitness.Core.DTOs.Pwa;

public sealed record WaterLogEntryDto(
    Guid Id,
    int AmountMl,
    DateTimeOffset CreatedAt);

public sealed record WaterReminderSettingsDto(
    bool Enabled,
    int IntervalMinutes,
    int StartHour,
    int EndHour,
    DateTimeOffset? LastSentAt,
    int ActivePushSubscriptionCount);

public sealed record DailyWaterSummaryDto(
    DateOnly Date,
    int ConsumedMl,
    int TargetMl,
    int RemainingMl,
    IReadOnlyList<WaterLogEntryDto> Entries,
    WaterReminderSettingsDto Reminder,
    string SourceNoteVi);

public sealed record AddWaterIntakeRequest(
    int AmountMl,
    DateOnly? Date = null);

public sealed record UndoWaterIntakeRequest(
    DateOnly? Date = null);

public sealed record UpdateWaterReminderRequest(
    bool Enabled,
    int IntervalMinutes = 90,
    int StartHour = 8,
    int EndHour = 21);

public sealed record MealPhotoUploadResultDto(
    string ObjectKey,
    string PreviewUrl,
    long SizeBytes,
    string ContentType,
    string? MealType,
    DateOnly LogDate,
    DateTimeOffset UploadedAt);

public sealed record StravaStatusDto(
    bool Connected,
    bool OAuthClientConfigured,
    string? AthleteId,
    string? AthleteName,
    string? Mode,
    DateTimeOffset? ConnectedAt);

public sealed record StravaAuthorizeUrlDto(
    string AuthorizeUrl,
    string State,
    bool IsSandboxFallback);

public sealed record StravaExchangeRequest(
    string Code,
    string? State = null,
    string? RedirectUri = null);

namespace SmartFitness.Core.DTOs.Notifications;

public sealed record NotificationDto(
    long Id,
    Guid UserId,
    string Type,
    string TypeLabel,
    string Title,
    string Body,
    string? DeepLink,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset CreatedAt);

public sealed record NotificationListDto(
    IReadOnlyList<NotificationDto> Items,
    int UnreadCount);

public sealed record NotificationUnreadCountDto(int UnreadCount);

public sealed record NotificationReadAllResultDto(int UpdatedCount, int UnreadCount);

public sealed record SavePushSubscriptionRequest(
    string Endpoint,
    string P256dh,
    string Auth,
    string? UserAgent = null);

public sealed record RemovePushSubscriptionRequest(string Endpoint);

public sealed record VapidPublicKeyDto(string? PublicKey, bool Configured);

public sealed record NotificationRealtimePayload(NotificationDto Notification, int UnreadCount);

public sealed record SubscriptionLifecycleResult(
    int ExpiredCount,
    int DepletedCount,
    int UnfrozenCount);

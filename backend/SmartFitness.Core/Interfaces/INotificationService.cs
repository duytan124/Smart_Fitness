using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface INotificationService
{
    Task<NotificationDto?> CreateAndDispatchAsync(
        Guid userId,
        NotificationType type,
        string title,
        string body,
        string? deepLink = null,
        string? dedupeKey = null,
        CancellationToken ct = default);

    Task<int> CreateAndDispatchBulkAsync(
        IReadOnlyList<Guid> userIds,
        NotificationType type,
        string title,
        string body,
        string? deepLink = null,
        Func<Guid, string>? dedupeKeyBuilder = null,
        CancellationToken ct = default);

    Task<NotificationDto> DispatchRetentionNotificationAsync(
        Guid memberId,
        string title,
        string body,
        Guid? approvedByUserId,
        string? note,
        CancellationToken ct = default);

    Task<NotificationListDto> ListUserNotificationsAsync(
        Guid userId,
        bool unreadOnly = false,
        int limit = 30,
        CancellationToken ct = default);

    Task<int> GetUnreadCountAsync(Guid userId, CancellationToken ct = default);

    Task<NotificationDto> MarkAsReadAsync(
        Guid userId,
        long notificationId,
        CancellationToken ct = default);

    Task<int> MarkAllAsReadAsync(Guid userId, CancellationToken ct = default);

    Task SavePushSubscriptionAsync(
        Guid userId,
        SavePushSubscriptionRequest req,
        CancellationToken ct = default);

    Task RemovePushSubscriptionAsync(
        Guid userId,
        string endpoint,
        CancellationToken ct = default);

    string? GetVapidPublicKey();
}

using SmartFitness.Core.DTOs.Notifications;

namespace SmartFitness.Core.Interfaces;

public interface INotificationRealtimeNotifier
{
    Task NotifyReceivedAsync(
        Guid userId,
        NotificationDto dto,
        int unreadCount,
        CancellationToken ct = default);

    Task NotifyUnreadCountChangedAsync(
        Guid userId,
        int unreadCount,
        CancellationToken ct = default);
}

using Microsoft.AspNetCore.SignalR;
using SmartFitness.Api.Hubs;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Services;

public sealed class SignalRNotificationRealtimeNotifier(
    IHubContext<NotificationsHub> hubContext) : INotificationRealtimeNotifier
{
    public Task NotifyReceivedAsync(
        Guid userId,
        NotificationDto dto,
        int unreadCount,
        CancellationToken ct = default)
    {
        var payload = new NotificationRealtimePayload(dto, unreadCount);
        return hubContext.Clients
            .Group(NotificationsHub.UserGroupName(userId))
            .SendAsync("ReceiveNotification", payload, ct);
    }

    public Task NotifyUnreadCountChangedAsync(
        Guid userId,
        int unreadCount,
        CancellationToken ct = default)
    {
        var payload = new NotificationUnreadCountDto(unreadCount);
        return hubContext.Clients
            .Group(NotificationsHub.UserGroupName(userId))
            .SendAsync("UnreadCountChanged", payload, ct);
    }
}

using Microsoft.AspNetCore.SignalR;
using SmartFitness.Api.Hubs;
using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Services;

public sealed class SignalRChatRealtimeNotifier(
    IHubContext<ChatHub> hubContext) : IChatRealtimeNotifier
{
    public Task NotifyMessageAsync(
        Guid threadId,
        DirectChatMessageDto message,
        CancellationToken ct = default)
    {
        return hubContext.Clients
            .Group(ChatHub.GroupName(threadId))
            .SendAsync("ReceiveMessage", message, ct);
    }

    public Task NotifyThreadReadOnlyChangedAsync(
        Guid threadId,
        bool isReadOnly,
        string? reason,
        CancellationToken ct = default)
    {
        var payload = new ThreadReadOnlyChangedDto(threadId, isReadOnly, reason);
        return hubContext.Clients
            .Group(ChatHub.GroupName(threadId))
            .SendAsync("ThreadReadOnlyChanged", payload, ct);
    }
}

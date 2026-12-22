using SmartFitness.Core.DTOs.Chat;

namespace SmartFitness.Core.Interfaces;

public interface IChatRealtimeNotifier
{
    Task NotifyMessageAsync(
        Guid threadId,
        DirectChatMessageDto message,
        CancellationToken ct = default);

    Task NotifyThreadReadOnlyChangedAsync(
        Guid threadId,
        bool isReadOnly,
        string? reason,
        CancellationToken ct = default);
}

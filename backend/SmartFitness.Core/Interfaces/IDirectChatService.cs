using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IDirectChatService
{
    Task<IReadOnlyList<DirectChatThreadDto>> ListThreadsAsync(
        Guid userId,
        UserRole role,
        CancellationToken ct = default);

    Task<DirectChatThreadDto> EnsureThreadForSubscriptionAsync(
        Guid requesterId,
        UserRole role,
        Guid? subscriptionId,
        CancellationToken ct = default);

    Task<DirectChatHistoryDto> GetMessagesAsync(
        Guid userId,
        UserRole role,
        Guid threadId,
        long? beforeId,
        int limit = 20,
        CancellationToken ct = default);

    Task<DirectChatMessageDto> SendMessageAsync(
        Guid senderId,
        UserRole role,
        Guid threadId,
        string? text,
        string? imageUrl,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<DirectChatMessageDto> UploadImageMessageAsync(
        Guid senderId,
        UserRole role,
        Guid threadId,
        string fileName,
        long fileSize,
        Stream content,
        string? caption = null,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<bool> IsThreadParticipantAsync(
        Guid userId,
        UserRole role,
        Guid threadId,
        CancellationToken ct = default);
}

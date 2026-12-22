using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IAiChatbotService
{
    Task<AiChatReplyDto> SendMessageAsync(
        Guid userId,
        UserRole actorRole,
        string question,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<AiChatHistoryDto> GetMessagesAsync(
        Guid userId,
        UserRole actorRole,
        long? beforeId,
        int limit = 20,
        CancellationToken ct = default);

    Task<IReadOnlyList<KnowledgeDocDto>> ListDocsAsync(CancellationToken ct = default);

    Task<KnowledgeDocDto> CreateDocAsync(
        CreateKnowledgeDocRequest request,
        Guid actorId,
        string? ipAddress = null,
        CancellationToken ct = default);
}

namespace SmartFitness.Core.DTOs.Ai;

/// <summary>
/// Tài liệu tri thức ẩn danh gửi sang ai-service (0% PII).
/// </summary>
public sealed record AiChatRagDocWire(
    string Code,
    string Title,
    string ContentChunk,
    IReadOnlyList<string> Tags);

/// <summary>
/// Payload gửi sang ai-service /ai/chat — TUYỆT ĐỐI 0% PII (không UserId, họ tên, email, SĐT).
/// </summary>
public sealed record AiChatProxyRequest(
    string Question,
    IReadOnlyList<AiChatRagDocWire> AllowedDocs,
    string? GeminiApiKey,
    string GeminiModel);

public sealed record AiChatRawPayload(
    string Answer,
    IReadOnlyList<string> MatchedDocTitles,
    bool IsFallback,
    bool IsMedicalRefusal);

public sealed record AiChatClientResult(
    bool Success,
    int StatusCode,
    AiChatRawPayload? Payload,
    string? Error);

public sealed record SendAiChatRequest(string Question);

public sealed record AiChatMessageDto(
    long Id,
    string Sender,
    string Content,
    bool IsFallback,
    bool IsMedicalRefusal,
    string VisibilityTier,
    DateTimeOffset CreatedAt);

public sealed record AiChatHistoryDto(
    IReadOnlyList<AiChatMessageDto> Items,
    bool HasMore,
    long? NextBeforeId,
    string Tier,
    string TierLabel);

public sealed record AiChatReplyDto(
    AiChatMessageDto UserMessage,
    AiChatMessageDto AssistantMessage,
    string Tier,
    string TierLabel,
    string DisclaimerVi,
    string AiDisclosureVi,
    string EscalationHintVi,
    IReadOnlyList<string> MatchedDocTitles,
    bool FromCache);

public sealed record KnowledgeDocDto(
    Guid Id,
    string Code,
    string Title,
    string ContentChunk,
    string Visibility,
    string VisibilityLabel,
    IReadOnlyList<string> Tags,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateKnowledgeDocRequest(
    string Code,
    string Title,
    string ContentChunk,
    string Visibility,
    IReadOnlyList<string>? Tags = null);

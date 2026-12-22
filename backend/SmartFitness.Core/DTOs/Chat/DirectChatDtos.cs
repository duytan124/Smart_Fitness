namespace SmartFitness.Core.DTOs.Chat;

public sealed record DirectChatThreadDto(
    Guid Id,
    Guid MemberId,
    string MemberName,
    Guid PtId,
    string PtName,
    Guid SubscriptionId,
    string? SubscriptionPlanName,
    bool IsReadOnly,
    string? ReadOnlyReason,
    DateTimeOffset? LastMessageAt,
    string? LastMessagePreview,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record DirectChatMessageDto(
    long Id,
    Guid ThreadId,
    Guid SenderId,
    string SenderName,
    string SenderRole,
    string? Text,
    string? ImageUrl,
    DateTimeOffset CreatedAt);

public sealed record DirectChatHistoryDto(
    DirectChatThreadDto Thread,
    IReadOnlyList<DirectChatMessageDto> Items,
    bool HasMore,
    long? NextBeforeId);

public sealed record EnsureDirectChatThreadRequest(Guid? SubscriptionId = null);

public sealed record SendDirectChatMessageRequest(string? Text = null, string? ImageUrl = null);

public sealed record ThreadReadOnlyChangedDto(
    Guid ThreadId,
    bool IsReadOnly,
    string? Reason);

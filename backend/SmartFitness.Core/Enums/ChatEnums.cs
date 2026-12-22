namespace SmartFitness.Core.Enums;

public enum KnowledgeVisibility
{
    Public,
    Internal
}

public enum AiChatSender
{
    User,
    Assistant
}

public static class ChatLabels
{
    public static string ToVietnameseLabel(this KnowledgeVisibility visibility) => visibility switch
    {
        KnowledgeVisibility.Public => "Công khai",
        KnowledgeVisibility.Internal => "Nội bộ (Hội viên Active)",
        _ => visibility.ToString()
    };

    public static string TierToVietnameseLabel(string tier) =>
        string.Equals(tier, "Full", StringComparison.OrdinalIgnoreCase)
            ? "Kho hội viên đầy đủ"
            : "Kho công khai";

    public static bool TryParseVisibility(string? raw, out KnowledgeVisibility visibility)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            visibility = default;
            return false;
        }

        return Enum.TryParse(raw.Trim(), ignoreCase: true, out visibility)
               && Enum.IsDefined(visibility);
    }
}

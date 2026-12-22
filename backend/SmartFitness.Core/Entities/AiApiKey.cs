using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class AiApiKey
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = "gemini";
    public string Label { get; set; } = string.Empty;
    public string KeyCiphertext { get; set; } = string.Empty;
    public string KeyIv { get; set; } = string.Empty;
    public string KeyHint { get; set; } = string.Empty;
    public AiKeyStatus Status { get; set; } = AiKeyStatus.Active;
    public DateTimeOffset? CooldownUntil { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public int FailureCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

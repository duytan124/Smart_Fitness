using SmartFitness.Core.Rules;

namespace SmartFitness.Infra.Services;

public sealed class AiKeyPoolOptions
{
    public const string SectionName = "AiKeyPool";

    public string EncryptionKey { get; init; } = string.Empty;
    public int CooldownSeconds { get; init; } = AiComplianceConstants.DefaultCooldownSeconds;
    public string GeminiModel { get; init; } = AiComplianceConstants.DefaultGeminiModel;
    public int RoadmapTimeoutSeconds { get; init; } = AiComplianceConstants.DefaultRoadmapTimeoutSeconds;

    public static bool IsPlaceholderOrEmpty(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return value.Trim().Equals("CHANGE_ME", StringComparison.OrdinalIgnoreCase);
    }
}

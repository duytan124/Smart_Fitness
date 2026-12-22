namespace SmartFitness.Infra.Services;

public sealed class AiServiceOptions
{
    public const string SectionName = "AiService";
    public const string DefaultBaseUrl = "http://localhost:8000";
    public const int DefaultExtractTimeoutSeconds = 20;
    public const int DefaultDailyExtractLimitPerPt = 10;

    public string BaseUrl { get; init; } = DefaultBaseUrl;
    public string InternalApiKey { get; init; } = string.Empty;
    public int ExtractTimeoutSeconds { get; init; } = DefaultExtractTimeoutSeconds;
    public int DailyExtractLimitPerPt { get; init; } = DefaultDailyExtractLimitPerPt;

    public static bool IsPlaceholderOrEmpty(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return value.Trim().Equals("CHANGE_ME", StringComparison.OrdinalIgnoreCase);
    }
}

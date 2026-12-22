using SmartFitness.Core.Rules;

namespace SmartFitness.Infra.Services;

public sealed class QrCheckinOptions
{
    public const string SectionName = "QrCheckin";
    public const int MinimumSecretKeyBytes = 32;

    public string SecretKey { get; set; } = string.Empty;
    public int TtlSeconds { get; set; } = DynamicQrSigner.DefaultTtlSeconds;
}

namespace SmartFitness.Infra.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumSecretKeyBytes = 32;
    public const int DefaultAccessTokenMinutes = 15;

    public string Issuer { get; set; } = "SmartFitness.Api";
    public string Audience { get; set; } = "SmartFitness.Client";
    public string SecretKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = DefaultAccessTokenMinutes;
}

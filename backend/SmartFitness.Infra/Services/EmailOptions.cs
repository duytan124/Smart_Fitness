namespace SmartFitness.Infra.Services;

public sealed class EmailOptions
{
    public const string SectionName = "Email";
    public const string ProviderConsole = "console";
    public const string ProviderSmtp = "smtp";
    public const int DefaultSmtpPort = 587;
    public const string DefaultFromName = "Smart Fitness";
    public const int DefaultTimeoutSeconds = 15;

    public string Provider { get; set; } = ProviderConsole;
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = DefaultSmtpPort;
    public string SmtpUser { get; set; } = string.Empty;
    public string SmtpPass { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = DefaultFromName;
    public bool EnableSsl { get; set; } = true;
    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;

    public bool UseSmtp() =>
        string.Equals(Provider?.Trim(), ProviderSmtp, StringComparison.OrdinalIgnoreCase) &&
        IsSmtpConfigured();

    public bool IsSmtpConfigured() =>
        !IsPlaceholderOrEmpty(SmtpHost) &&
        SmtpPort is > 0 and <= 65535 &&
        !IsPlaceholderOrEmpty(SmtpUser) &&
        !IsPlaceholderOrEmpty(SmtpPass) &&
        !string.IsNullOrWhiteSpace(ResolveFromAddress());

    public string ResolveFromAddress() =>
        !IsPlaceholderOrEmpty(FromAddress)
            ? FromAddress.Trim()
            : (!IsPlaceholderOrEmpty(SmtpUser) ? SmtpUser.Trim() : string.Empty);

    public static bool IsPlaceholderOrEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value.Trim(), "CHANGE_ME", StringComparison.OrdinalIgnoreCase);
}

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.Services;

/// <summary>
/// Cài đặt Web Push thật theo chuẩn VAPID (RFC 8291/8292).
/// Tự động sinh và tái sử dụng cặp khóa VAPID cục bộ ở môi trường Development nếu chưa cấu hình trong .env/appsettings.
/// </summary>
public sealed class VapidWebPushClient : IWebPushClient, IDisposable
{
    private const string DefaultSubject = "mailto:admin@smartfitness.local";
    private const string DevKeysFileName = ".vapid-dev-keys.json";

    private readonly WebPush.WebPushClient _client = new();
    private readonly ILogger<VapidWebPushClient> _logger;
    private readonly string _subject;
    private readonly string? _vapidPrivateKey;

    public string? VapidPublicKey { get; }

    private sealed record PersistedVapidKeys(string PublicKey, string PrivateKey);

    public VapidWebPushClient(
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<VapidWebPushClient> logger)
    {
        _logger = logger;

        var configuredSubject = configuration["WebPush:Subject"]?.Trim();
        _subject = string.IsNullOrWhiteSpace(configuredSubject) ? DefaultSubject : configuredSubject;

        var configuredPublic = NormalizeKey(configuration["WebPush:PublicKey"]);
        var configuredPrivate = NormalizeKey(configuration["WebPush:PrivateKey"]);

        if (!string.IsNullOrWhiteSpace(configuredPublic) && !string.IsNullOrWhiteSpace(configuredPrivate))
        {
            VapidPublicKey = configuredPublic;
            _vapidPrivateKey = configuredPrivate;
            return;
        }

        if (environment.IsDevelopment())
        {
            var devKeys = LoadOrCreateDevVapidKeys(environment.ContentRootPath);
            VapidPublicKey = devKeys.PublicKey;
            _vapidPrivateKey = devKeys.PrivateKey;
            return;
        }

        VapidPublicKey = configuredPublic;
        _vapidPrivateKey = configuredPrivate;
    }

    public async Task SendAsync(
        PushSubscriptionRecord sub,
        string title,
        string body,
        string? deepLink,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sub);

        if (string.IsNullOrWhiteSpace(VapidPublicKey) || string.IsNullOrWhiteSpace(_vapidPrivateKey))
        {
            _logger.LogDebug(
                "Bỏ qua gửi Web Push cho user={UserId} do chưa cấu hình đầy đủ WebPush:PublicKey và WebPush:PrivateKey.",
                sub.UserId);
            return;
        }

        var targetUrl = string.IsNullOrWhiteSpace(deepLink) ? "/" : deepLink;
        var payload = JsonSerializer.Serialize(new
        {
            title,
            body,
            deepLink = targetUrl,
            url = targetUrl
        });

        var subscription = new WebPush.PushSubscription(sub.Endpoint, sub.P256dh, sub.Auth);
        var vapidDetails = new WebPush.VapidDetails(_subject, VapidPublicKey, _vapidPrivateKey);

        try
        {
            await _client.SendNotificationAsync(subscription, payload, vapidDetails, ct);
        }
        catch (WebPush.WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            _logger.LogInformation(
                "Push subscription đã hết hạn hoặc bị thu hồi trên trình duyệt (status={StatusCode}, subscription={SubscriptionId}, user={UserId}).",
                (int)ex.StatusCode,
                sub.Id,
                sub.UserId);
        }
    }

    public void Dispose()
    {
        _client.Dispose();
    }

    private static string? NormalizeKey(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) ||
            string.Equals(trimmed, "CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmed;
    }

    private PersistedVapidKeys LoadOrCreateDevVapidKeys(string contentRootPath)
    {
        var keyFilePath = Path.Combine(contentRootPath, DevKeysFileName);
        try
        {
            if (File.Exists(keyFilePath))
            {
                var raw = File.ReadAllText(keyFilePath);
                var existing = JsonSerializer.Deserialize<PersistedVapidKeys>(raw);
                if (!string.IsNullOrWhiteSpace(existing?.PublicKey) &&
                    !string.IsNullOrWhiteSpace(existing.PrivateKey))
                {
                    return existing;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể đọc file khóa VAPID dev {Path}; sẽ tạo cặp khóa mới.", keyFilePath);
        }

        var generated = WebPush.VapidHelper.GenerateVapidKeys();
        var created = new PersistedVapidKeys(generated.PublicKey, generated.PrivateKey);

        try
        {
            var json = JsonSerializer.Serialize(created, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(keyFilePath, json);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể lưu file khóa VAPID dev {Path} (vẫn dùng khóa trong bộ nhớ).", keyFilePath);
        }

        return created;
    }
}

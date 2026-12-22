using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.Services;

/// <summary>
/// Cài đặt Web Push mặc định an toàn khi chưa cấu hình khóa VAPID hoặc chưa gắn thư viện đẩy bên ngoài.
/// </summary>
public sealed class NoOpWebPushClient : IWebPushClient
{
    private readonly IHostEnvironment _environment;
    private readonly ILogger<NoOpWebPushClient> _logger;

    public string? VapidPublicKey { get; }

    public NoOpWebPushClient(
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<NoOpWebPushClient> logger)
    {
        _environment = environment;
        _logger = logger;

        var configuredKey = configuration["WebPush:PublicKey"]?.Trim();
        VapidPublicKey = string.IsNullOrWhiteSpace(configuredKey) ? null : configuredKey;
    }

    public Task SendAsync(
        PushSubscriptionRecord sub,
        string title,
        string body,
        string? deepLink,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sub);

        if (_environment.IsDevelopment())
        {
            // Không ghi endpoint, khóa p256dh hay auth để đảm bảo ẩn thông tin nhạy cảm.
            _logger.LogInformation(
                "[NoOpWebPush] Đã ghi nhận ý định gửi Web Push cho user={UserId}, subscription={SubscriptionId}, title={Title}, deepLink={DeepLink}, vapidConfigured={VapidConfigured}",
                sub.UserId,
                sub.Id,
                title,
                deepLink ?? string.Empty,
                VapidPublicKey is not null);
        }

        return Task.CompletedTask;
    }
}

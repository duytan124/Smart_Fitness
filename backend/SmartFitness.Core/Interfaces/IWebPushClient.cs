using SmartFitness.Core.Entities;

namespace SmartFitness.Core.Interfaces;

public interface IWebPushClient
{
    string? VapidPublicKey { get; }

    Task SendAsync(
        PushSubscriptionRecord sub,
        string title,
        string body,
        string? deepLink,
        CancellationToken ct = default);
}

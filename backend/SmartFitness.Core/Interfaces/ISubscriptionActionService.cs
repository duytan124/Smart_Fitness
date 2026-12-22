using SmartFitness.Core.DTOs.Billing;

namespace SmartFitness.Core.Interfaces;

public interface ISubscriptionActionService
{
    Task<FreezeActionResponse> FreezeSubscriptionAsync(
        Guid subscriptionId,
        Guid actorId,
        FreezeSubscriptionRequest request,
        CancellationToken ct = default,
        string? ipAddress = null);

    Task<FreezeActionResponse> UnfreezeSubscriptionAsync(
        Guid subscriptionId,
        Guid actorId,
        CancellationToken ct = default,
        string? ipAddress = null);

    Task<SwitchPtResponse> SwitchPtAsync(
        Guid subscriptionId,
        Guid actorId,
        SwitchPtRequest request,
        CancellationToken ct = default,
        string? ipAddress = null);
}

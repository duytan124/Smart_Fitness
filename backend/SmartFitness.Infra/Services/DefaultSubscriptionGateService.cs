using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.Services;

/// <summary>
/// Framework placeholder until M2 connects the Subscriptions table.
/// </summary>
public sealed class DefaultSubscriptionGateService : ISubscriptionGateService
{
    public Task<SubscriptionStatus> GetMemberStatusAsync(Guid memberId, CancellationToken ct = default)
    {
        return Task.FromResult(SubscriptionStatus.None);
    }
}

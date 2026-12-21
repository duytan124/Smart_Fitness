using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface ISubscriptionGateService
{
    Task<SubscriptionStatus> GetMemberStatusAsync(Guid memberId, CancellationToken ct = default);
}

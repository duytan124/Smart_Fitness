using SmartFitness.Core.DTOs.Billing;

namespace SmartFitness.Core.Interfaces;

public interface ISubscriptionQueryService
{
    Task<MemberSubscriptionsOverviewDto> GetMemberSubscriptionsAsync(
        Guid memberId,
        CancellationToken ct = default);
}

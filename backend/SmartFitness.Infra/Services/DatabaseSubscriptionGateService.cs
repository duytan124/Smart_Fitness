using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

/// <summary>
/// Kiểm tra trạng thái gói hội viên thực tế từ bảng subscriptions (BR-36).
/// </summary>
public sealed class DatabaseSubscriptionGateService(
    SmartFitnessDbContext dbContext) : ISubscriptionGateService
{
    public async Task<SubscriptionStatus> GetMemberStatusAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var nowUtc = VietnamTime.NowUtc;

        var hvSubscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.MemberId == memberId && s.Kind == SubscriptionKind.Hv)
            .Select(s => new { s.Status, s.EndAt })
            .ToListAsync(ct);

        if (hvSubscriptions.Count == 0)
        {
            return SubscriptionStatus.None;
        }

        if (hvSubscriptions.Any(s =>
                s.Status == SubscriptionRecordStatus.Active && s.EndAt > nowUtc))
        {
            return SubscriptionStatus.Active;
        }

        if (hvSubscriptions.Any(s => s.Status == SubscriptionRecordStatus.Frozen))
        {
            return SubscriptionStatus.Frozen;
        }

        return SubscriptionStatus.Expired;
    }
}

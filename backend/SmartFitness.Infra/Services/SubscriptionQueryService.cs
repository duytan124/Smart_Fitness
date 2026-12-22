using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class SubscriptionQueryService(
    SmartFitnessDbContext dbContext,
    ISubscriptionGateService subscriptionGateService) : ISubscriptionQueryService
{
    public async Task<MemberSubscriptionsOverviewDto> GetMemberSubscriptionsAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var memberExists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);

        if (!memberExists)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);
        }

        var nowUtc = VietnamTime.NowUtc;
        var gateStatus = await subscriptionGateService.GetMemberStatusAsync(memberId, ct);

        var rows = await dbContext.Subscriptions
            .AsNoTracking()
            .Include(s => s.MembershipPlan)
            .Include(s => s.PtPackage)
            .Where(s => s.MemberId == memberId)
            .OrderByDescending(s => s.CreatedAt)
            .ThenByDescending(s => s.EndAt)
            .ToListAsync(ct);

        var ptIds = rows
            .Where(s => s.AssignedPtId.HasValue)
            .Select(s => s.AssignedPtId!.Value)
            .Distinct()
            .ToList();

        var ptNameMap = ptIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await dbContext.Users
                .AsNoTracking()
                .Where(u => ptIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var mapped = rows
            .Select(s => MapSubscription(s, ptNameMap, nowUtc))
            .ToList();

        var hvSubscriptions = mapped
            .Where(s => string.Equals(s.Kind, nameof(SubscriptionKind.Hv), StringComparison.Ordinal))
            .ToList();

        var ptSubscriptions = mapped
            .Where(s => string.Equals(s.Kind, nameof(SubscriptionKind.Pt), StringComparison.Ordinal))
            .ToList();

        return new MemberSubscriptionsOverviewDto(
            MemberId: memberId,
            CurrentGateStatus: gateStatus.ToString(),
            HvSubscriptions: hvSubscriptions,
            PtSubscriptions: ptSubscriptions);
    }

    private static SubscriptionDto MapSubscription(
        Subscription s,
        IReadOnlyDictionary<Guid, string> ptNameMap,
        DateTimeOffset nowUtc)
    {
        var remainingSessions = s.TotalSessions.HasValue
            ? Math.Max(0, s.TotalSessions.Value - s.UsedSessions - s.HeldSessions)
            : (int?)null;

        var effectiveStatus = s.Status switch
        {
            SubscriptionRecordStatus.Frozen => SubscriptionRecordStatus.Frozen,
            SubscriptionRecordStatus.Expired => SubscriptionRecordStatus.Expired,
            SubscriptionRecordStatus.Depleted => SubscriptionRecordStatus.Depleted,
            _ when s.EndAt <= nowUtc => SubscriptionRecordStatus.Expired,
            _ => s.Status
        };

        var planName = s.Kind == SubscriptionKind.Hv
            ? s.MembershipPlan?.Name
            : s.PtPackage?.Name;

        string? assignedPtName = null;
        if (s.AssignedPtId.HasValue && ptNameMap.TryGetValue(s.AssignedPtId.Value, out var name))
        {
            assignedPtName = name;
        }

        return new SubscriptionDto(
            Id: s.Id,
            MemberId: s.MemberId,
            Kind: s.Kind.ToString(),
            MembershipPlanId: s.MembershipPlanId,
            PtPackageId: s.PtPackageId,
            PlanName: planName,
            InvoiceId: s.InvoiceId,
            Status: s.Status.ToString(),
            EffectiveStatus: effectiveStatus.ToString(),
            StartAt: s.StartAt,
            EndAt: s.EndAt,
            TotalSessions: s.TotalSessions,
            UsedSessions: s.UsedSessions,
            HeldSessions: s.HeldSessions,
            RemainingSessions: remainingSessions,
            AssignedPtId: s.AssignedPtId,
            AssignedPtName: assignedPtName,
            SellerPtId: s.SellerPtId,
            CommissionRateSnapshot: s.CommissionRateSnapshot,
            FreezeUsed: s.FreezeUsed,
            FrozenAt: s.FrozenAt,
            DurationMonthsSnapshot: s.DurationMonthsSnapshot,
            CreatedAt: s.CreatedAt,
            UpdatedAt: s.UpdatedAt);
    }
}

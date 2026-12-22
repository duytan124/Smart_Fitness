using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class Subscription
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public SubscriptionKind Kind { get; set; }
    public Guid? MembershipPlanId { get; set; }
    public Guid? PtPackageId { get; set; }
    public Guid? InvoiceId { get; set; }
    public SubscriptionRecordStatus Status { get; set; } = SubscriptionRecordStatus.Active;
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public int? TotalSessions { get; set; }
    public int UsedSessions { get; set; }
    public int HeldSessions { get; set; }
    public Guid? AssignedPtId { get; set; }
    public Guid? SellerPtId { get; set; }
    public decimal CommissionRateSnapshot { get; set; }
    public bool FreezeUsed { get; set; }
    public DateTimeOffset? FrozenAt { get; set; }
    public int DurationMonthsSnapshot { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Member { get; set; }
    public MembershipPlan? MembershipPlan { get; set; }
    public PtPackage? PtPackage { get; set; }
}

using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class Invoice
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public SubscriptionKind PlanKind { get; set; }
    public Guid? MembershipPlanId { get; set; }
    public Guid? PtPackageId { get; set; }
    public Guid? AssignedPtId { get; set; }
    public Guid? SellerPtId { get; set; }
    public Guid? PromotionId { get; set; }
    public decimal OriginalAmountVnd { get; set; }
    public decimal DiscountAmountVnd { get; set; }
    public decimal FinalAmountVnd { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.VnPay;
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Pending;
    public string VnpTxnRef { get; set; } = string.Empty;
    public string? VnpTransactionNo { get; set; }
    public string? VnpResponseCode { get; set; }
    public Guid? StaffId { get; set; }
    public int QueryDrAttempts { get; set; }
    public DateTimeOffset? LastQueryDrAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Member { get; set; }
    public MembershipPlan? MembershipPlan { get; set; }
    public PtPackage? PtPackage { get; set; }
    public Promotion? Promotion { get; set; }
}

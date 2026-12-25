namespace SmartFitness.Core.Entities;

public class MemberVoucher
{
    public Guid Id { get; set; }
    public Guid PromotionId { get; set; }
    public Guid MemberId { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public bool IsUsed { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public Guid? InvoiceId { get; set; }

    public Promotion? Promotion { get; set; }
    public User? Member { get; set; }
    public Invoice? Invoice { get; set; }
}

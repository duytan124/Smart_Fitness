using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class PtViolationLedger
{
    public Guid Id { get; set; }
    public Guid PtId { get; set; }
    public Guid? BookingId { get; set; }
    public PtViolationType ViolationType { get; set; }
    public decimal Points { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Explanation { get; set; }
    public DateTimeOffset? ExplanationSubmittedAt { get; set; }
    public DateTimeOffset ExplanationDeadlineAt { get; set; }
    public Guid? WaivedByUserId { get; set; }
    public string? WaiveReason { get; set; }
    public DateTimeOffset? WaivedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public User? Pt { get; set; }
    public User? WaivedByUser { get; set; }
}

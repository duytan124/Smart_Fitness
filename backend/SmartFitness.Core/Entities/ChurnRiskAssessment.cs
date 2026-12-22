using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class ChurnRiskAssessment
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public DateOnly AssessmentDate { get; set; }
    public ChurnAssessmentMode Mode { get; set; } = ChurnAssessmentMode.RuleBased;
    public decimal RiskScore { get; set; }
    public ChurnRiskLevel RiskLevel { get; set; } = ChurnRiskLevel.Low;
    public int DaysSinceLastActivity { get; set; }
    public string TopReasonsJson { get; set; } = "[]";
    public DateTimeOffset? AdminApprovedAt { get; set; }
    public Guid? AdminApprovedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public User? Member { get; set; }
}

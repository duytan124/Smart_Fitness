using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class MemberInjury
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string InjuryCode { get; set; } = string.Empty;
    public InjurySeverity Severity { get; set; } = InjurySeverity.Moderate;
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public User? Member { get; set; }
}

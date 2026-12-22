using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class PtProfile
{
    public Guid UserId { get; set; }
    public PtTier Tier { get; set; } = PtTier.Junior;
    public decimal BaseSalaryVnd { get; set; }
    public decimal SessionRateVnd { get; set; }
    public decimal CommissionPercent { get; set; }
    public string? Bio { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public User? User { get; set; }
}

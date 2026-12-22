using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class PayrollPeriod
{
    public Guid Id { get; set; }
    public Guid PtId { get; set; }
    public string YearMonth { get; set; } = string.Empty;
    public decimal BaseSalaryVnd { get; set; }
    public int PayableSessionsCount { get; set; }
    public decimal SessionPayVnd { get; set; }
    public decimal CommissionVnd { get; set; }
    public decimal AdjustmentVnd { get; set; }
    public decimal TotalVnd { get; set; }
    public PayrollPeriodStatus Status { get; set; } = PayrollPeriodStatus.Draft;
    public DateTimeOffset? LockedAt { get; set; }
    public Guid? LockedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public User? Pt { get; set; }
    public List<PayrollLine> Lines { get; set; } = [];
}

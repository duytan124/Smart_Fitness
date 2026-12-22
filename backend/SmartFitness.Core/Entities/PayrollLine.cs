using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class PayrollLine
{
    public Guid Id { get; set; }
    public Guid PayrollPeriodId { get; set; }
    public PayrollLineKind Kind { get; set; }
    public Guid? BookingId { get; set; }
    public Guid? InvoiceId { get; set; }
    public decimal AmountVnd { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    public PayrollPeriod? PayrollPeriod { get; set; }
}

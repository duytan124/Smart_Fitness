namespace SmartFitness.Core.Entities;

/// <summary>
/// Bản chụp chỉ số cơ thể bất biến (append-only snapshot). Không bao giờ ghi đè bản ghi cũ.
/// </summary>
public class BodyMeasurement
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public decimal HeightCm { get; set; }
    public decimal WeightKg { get; set; }
    public decimal Bmi { get; set; }
    public decimal? ReeKcal { get; set; }
    public decimal? TdeeKcal { get; set; }
    public bool IsUnder18 { get; set; }
    public string FormulaVersion { get; set; } = string.Empty;
    public DateTimeOffset MeasuredAt { get; set; }
    public User? Member { get; set; }
}

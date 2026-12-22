using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class CheckinLog
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public CheckinMethod Method { get; set; } = CheckinMethod.Qr;
    public Guid? StaffId { get; set; }
    public CheckinStatus Status { get; set; } = CheckinStatus.Success;
    public string? RejectReason { get; set; }
    public bool IsFirstCheckinToday { get; set; }
    public DateOnly VietnamDate { get; set; }
    public DateTimeOffset CheckedInAt { get; set; }

    public User? Member { get; set; }
    public User? Staff { get; set; }
}

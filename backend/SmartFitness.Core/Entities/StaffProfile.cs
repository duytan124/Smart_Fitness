namespace SmartFitness.Core.Entities;

public class StaffProfile
{
    public Guid UserId { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public DateOnly HiredAt { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public User? User { get; set; }
}

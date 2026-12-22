using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class GymEquipment
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Zone { get; set; } = string.Empty;
    public string? Description { get; set; }
    public GymEquipmentStatus Status { get; set; } = GymEquipmentStatus.Available;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<EquipmentMaintenanceLog> MaintenanceLogs { get; set; } = [];
}

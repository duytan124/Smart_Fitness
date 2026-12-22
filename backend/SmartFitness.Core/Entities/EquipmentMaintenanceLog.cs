using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Entities;

public class EquipmentMaintenanceLog
{
    public Guid Id { get; set; }
    public Guid EquipmentId { get; set; }
    public GymEquipmentStatus StatusBefore { get; set; }
    public GymEquipmentStatus StatusAfter { get; set; }
    public string Note { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public GymEquipment? Equipment { get; set; }
}

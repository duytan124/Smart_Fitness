using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Interfaces;

public interface IEquipmentService
{
    Task<IReadOnlyList<EquipmentDto>> ListAsync(
        GymEquipmentStatus? status = null,
        string? zone = null,
        string? search = null,
        CancellationToken ct = default);

    Task<EquipmentDto> CreateAsync(
        Guid actorId,
        CreateEquipmentRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<EquipmentDto> UpdateAsync(
        Guid actorId,
        Guid id,
        UpdateEquipmentRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<EquipmentMaintenanceLogDto> RecordMaintenanceAsync(
        Guid actorId,
        Guid id,
        RecordMaintenanceRequest request,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<EquipmentLookupDto> LookupByCodeAsync(
        string code,
        CancellationToken ct = default);

    Task<IReadOnlyList<EquipmentMaintenanceLogDto>> ListMaintenanceLogsAsync(
        Guid equipmentId,
        CancellationToken ct = default);
}

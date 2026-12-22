namespace SmartFitness.Core.DTOs.Equipment;

public sealed record EquipmentDto(
    Guid Id,
    string Code,
    string Name,
    string Zone,
    string? Description,
    string Status,
    string StatusLabel,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Kết quả tra cứu thiết bị bằng mã QR tĩnh (BR-04): chỉ chứa thông tin thiết bị công khai,
/// tuyệt đối không chứa dữ liệu cá nhân (PII).
/// </summary>
public sealed record EquipmentLookupDto(
    Guid Id,
    string Code,
    string Name,
    string Zone,
    string? Description,
    string Status,
    string StatusLabel,
    bool IsDecommissioned,
    string? Message);

public sealed record EquipmentMaintenanceLogDto(
    Guid Id,
    Guid EquipmentId,
    string StatusBefore,
    string StatusBeforeLabel,
    string StatusAfter,
    string StatusAfterLabel,
    string Note,
    Guid ActorId,
    string? ActorName,
    DateTimeOffset CreatedAt);

public sealed record CreateEquipmentRequest(
    string Code,
    string Name,
    string Zone,
    string? Description);

public sealed record UpdateEquipmentRequest(
    string? Name,
    string? Zone,
    string? Description,
    string? Status = null,
    string? Note = null);

public sealed record RecordMaintenanceRequest(
    string StatusAfter,
    string Note);

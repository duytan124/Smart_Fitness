using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed partial class EquipmentService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IEquipmentService
{
    private const int MaxCodeLength = 32;
    private const int MaxNameLength = 150;
    private const int MaxZoneLength = 100;
    private const int MaxDescriptionLength = 1000;
    private const int MaxNoteLength = 1000;

    [GeneratedRegex("^[A-Z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidCodeRegex();

    public async Task<IReadOnlyList<EquipmentDto>> ListAsync(
        GymEquipmentStatus? status = null,
        string? zone = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var query = dbContext.GymEquipments.AsNoTracking();

        if (status.HasValue)
        {
            query = query.Where(e => e.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(zone))
        {
            var normalizedZone = zone.Trim().ToLowerInvariant();
            query = query.Where(e => e.Zone.ToLower().Contains(normalizedZone));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim().ToLowerInvariant();
            query = query.Where(e =>
                e.Code.ToLower().Contains(keyword)
                || e.Name.ToLower().Contains(keyword)
                || e.Zone.ToLower().Contains(keyword)
                || (e.Description != null && e.Description.ToLower().Contains(keyword)));
        }

        var items = await query
            .OrderBy(e => e.Zone)
            .ThenBy(e => e.Code)
            .ToListAsync(ct);

        return items.Select(MapEquipment).ToList();
    }

    public async Task<EquipmentDto> CreateAsync(
        Guid actorId,
        CreateEquipmentRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var code = NormalizeAndValidateCode(request.Code);
        var name = ValidateRequiredText(
            request.Name,
            MaxNameLength,
            "INVALID_EQUIPMENT_NAME",
            "Vui lòng nhập tên thiết bị.",
            $"Tên thiết bị không được vượt quá {MaxNameLength} ký tự.");
        var zone = ValidateRequiredText(
            request.Zone,
            MaxZoneLength,
            "INVALID_EQUIPMENT_ZONE",
            "Vui lòng nhập khu vực đặt thiết bị.",
            $"Khu vực đặt thiết bị không được vượt quá {MaxZoneLength} ký tự.");
        var description = NormalizeOptionalText(
            request.Description,
            MaxDescriptionLength,
            "INVALID_EQUIPMENT_DESCRIPTION",
            $"Mô tả thiết bị không được vượt quá {MaxDescriptionLength} ký tự.");

        var duplicateExists = await dbContext.GymEquipments
            .AsNoTracking()
            .AnyAsync(e => e.Code == code, ct);
        if (duplicateExists)
        {
            throw new DomainException(
                "EQUIPMENT_CODE_EXISTS",
                $"Mã thiết bị '{code}' đã tồn tại trong hệ thống.",
                409);
        }

        var nowUtc = VietnamTime.NowUtc;
        var equipment = new GymEquipment
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = name,
            Zone = zone,
            Description = description,
            Status = GymEquipmentStatus.Available,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.GymEquipments.Add(equipment);
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            throw new DomainException(
                "EQUIPMENT_CODE_EXISTS",
                $"Mã thiết bị '{code}' đã tồn tại trong hệ thống.",
                409,
                ex);
        }

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "EQUIPMENT_CREATED",
            entity: "GymEquipment",
            entityId: equipment.Id.ToString(),
            metadata: new
            {
                code = equipment.Code,
                name = equipment.Name,
                zone = equipment.Zone,
                status = equipment.Status.ToString()
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapEquipment(equipment);
    }

    public async Task<EquipmentDto> UpdateAsync(
        Guid actorId,
        Guid id,
        UpdateEquipmentRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var equipment = await dbContext.GymEquipments.FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new DomainException("EQUIPMENT_NOT_FOUND", "Không tìm thấy thiết bị.", 404);

        var statusBefore = equipment.Status;
        var statusChanged = false;
        EquipmentMaintenanceLog? maintenanceLog = null;

        if (request.Name is not null)
        {
            equipment.Name = ValidateRequiredText(
                request.Name,
                MaxNameLength,
                "INVALID_EQUIPMENT_NAME",
                "Vui lòng nhập tên thiết bị.",
                $"Tên thiết bị không được vượt quá {MaxNameLength} ký tự.");
        }

        if (request.Zone is not null)
        {
            equipment.Zone = ValidateRequiredText(
                request.Zone,
                MaxZoneLength,
                "INVALID_EQUIPMENT_ZONE",
                "Vui lòng nhập khu vực đặt thiết bị.",
                $"Khu vực đặt thiết bị không được vượt quá {MaxZoneLength} ký tự.");
        }

        if (request.Description is not null)
        {
            equipment.Description = NormalizeOptionalText(
                request.Description,
                MaxDescriptionLength,
                "INVALID_EQUIPMENT_DESCRIPTION",
                $"Mô tả thiết bị không được vượt quá {MaxDescriptionLength} ký tự.");
        }

        var nowUtc = VietnamTime.NowUtc;

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var newStatus = ParseStatusOrThrow(request.Status);
            if (newStatus != equipment.Status)
            {
                var note = ValidateRequiredText(
                    request.Note,
                    MaxNoteLength,
                    "MAINTENANCE_NOTE_REQUIRED",
                    "Vui lòng nhập ghi chú bảo trì khi thay đổi trạng thái thiết bị.",
                    $"Ghi chú bảo trì không được vượt quá {MaxNoteLength} ký tự.");

                maintenanceLog = new EquipmentMaintenanceLog
                {
                    Id = Guid.NewGuid(),
                    EquipmentId = equipment.Id,
                    StatusBefore = statusBefore,
                    StatusAfter = newStatus,
                    Note = note,
                    ActorId = actorId,
                    CreatedAt = nowUtc
                };

                dbContext.EquipmentMaintenanceLogs.Add(maintenanceLog);
                equipment.Status = newStatus;
                statusChanged = true;
            }
        }

        equipment.UpdatedAt = nowUtc;
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "EQUIPMENT_UPDATED",
            entity: "GymEquipment",
            entityId: equipment.Id.ToString(),
            metadata: new
            {
                code = equipment.Code,
                name = equipment.Name,
                zone = equipment.Zone,
                statusBefore = statusBefore.ToString(),
                statusAfter = equipment.Status.ToString(),
                statusChanged,
                maintenanceLogId = maintenanceLog?.Id
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapEquipment(equipment);
    }

    public async Task<EquipmentMaintenanceLogDto> RecordMaintenanceAsync(
        Guid actorId,
        Guid id,
        RecordMaintenanceRequest request,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var equipment = await dbContext.GymEquipments.FirstOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new DomainException("EQUIPMENT_NOT_FOUND", "Không tìm thấy thiết bị.", 404);

        var statusAfter = ParseStatusOrThrow(request.StatusAfter);
        var note = ValidateRequiredText(
            request.Note,
            MaxNoteLength,
            "MAINTENANCE_NOTE_REQUIRED",
            "Vui lòng nhập ghi chú bảo trì.",
            $"Ghi chú bảo trì không được vượt quá {MaxNoteLength} ký tự.");

        var statusBefore = equipment.Status;
        var nowUtc = VietnamTime.NowUtc;

        var log = new EquipmentMaintenanceLog
        {
            Id = Guid.NewGuid(),
            EquipmentId = equipment.Id,
            StatusBefore = statusBefore,
            StatusAfter = statusAfter,
            Note = note,
            ActorId = actorId,
            CreatedAt = nowUtc
        };

        dbContext.EquipmentMaintenanceLogs.Add(log);
        equipment.Status = statusAfter;
        equipment.UpdatedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: nameof(UserRole.Admin),
            action: "EQUIPMENT_MAINTENANCE_RECORDED",
            entity: "GymEquipment",
            entityId: equipment.Id.ToString(),
            metadata: new
            {
                logId = log.Id,
                code = equipment.Code,
                statusBefore = statusBefore.ToString(),
                statusAfter = statusAfter.ToString(),
                note
            },
            ipAddress: ipAddress,
            ct: ct);

        var actorName = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == actorId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct);

        return MapLog(log, actorName);
    }

    public async Task<EquipmentLookupDto> LookupByCodeAsync(
        string code,
        CancellationToken ct = default)
    {
        var normalizedCode = NormalizeCodeForLookup(code);
        var equipment = await dbContext.GymEquipments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Code == normalizedCode, ct)
            ?? throw new DomainException(
                "EQUIPMENT_NOT_FOUND",
                $"Không tìm thấy thiết bị với mã '{normalizedCode}'.",
                404);

        var isDecommissioned = equipment.Status == GymEquipmentStatus.Decommissioned;
        var message = equipment.Status switch
        {
            GymEquipmentStatus.Decommissioned => "Thiết bị đã ngừng sử dụng.",
            GymEquipmentStatus.Broken => "Cảnh báo: Thiết bị đang hỏng, vui lòng không sử dụng.",
            GymEquipmentStatus.Maintenance => "Lưu ý: Thiết bị đang được bảo trì, vui lòng sử dụng thiết bị khác.",
            _ => null
        };

        return new EquipmentLookupDto(
            equipment.Id,
            equipment.Code,
            equipment.Name,
            equipment.Zone,
            equipment.Description,
            equipment.Status.ToString(),
            equipment.Status.ToVietnameseLabel(),
            isDecommissioned,
            message);
    }

    public async Task<IReadOnlyList<EquipmentMaintenanceLogDto>> ListMaintenanceLogsAsync(
        Guid equipmentId,
        CancellationToken ct = default)
    {
        var exists = await dbContext.GymEquipments
            .AsNoTracking()
            .AnyAsync(e => e.Id == equipmentId, ct);
        if (!exists)
        {
            throw new DomainException("EQUIPMENT_NOT_FOUND", "Không tìm thấy thiết bị.", 404);
        }

        var logs = await dbContext.EquipmentMaintenanceLogs
            .AsNoTracking()
            .Where(l => l.EquipmentId == equipmentId)
            .OrderByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.Id)
            .ToListAsync(ct);

        if (logs.Count == 0)
        {
            return [];
        }

        var actorIds = logs.Select(l => l.ActorId).Distinct().ToList();
        var actorNames = await dbContext.Users
            .AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        return logs
            .Select(l => MapLog(l, actorNames.TryGetValue(l.ActorId, out var name) ? name : null))
            .ToList();
    }

    private static string NormalizeAndValidateCode(string? raw)
    {
        var normalized = (raw ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalized))
        {
            throw new DomainException(
                "INVALID_EQUIPMENT_CODE",
                "Vui lòng nhập mã thiết bị.",
                400);
        }

        if (normalized.Length > MaxCodeLength)
        {
            throw new DomainException(
                "INVALID_EQUIPMENT_CODE",
                $"Mã thiết bị không được vượt quá {MaxCodeLength} ký tự.",
                400);
        }

        if (!ValidCodeRegex().IsMatch(normalized))
        {
            throw new DomainException(
                "INVALID_EQUIPMENT_CODE",
                "Mã thiết bị chỉ được chứa chữ cái không dấu, chữ số, dấu gạch ngang (-) hoặc gạch dưới (_), không có khoảng trắng.",
                400);
        }

        return normalized;
    }

    private static string NormalizeCodeForLookup(string? raw)
    {
        var normalized = (raw ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalized))
        {
            throw new DomainException(
                "INVALID_EQUIPMENT_CODE",
                "Vui lòng nhập mã thiết bị cần tra cứu.",
                400);
        }

        return normalized;
    }

    private static GymEquipmentStatus ParseStatusOrThrow(string? raw)
    {
        if (!EquipmentLabels.TryParseStatus(raw, out var status))
        {
            throw new DomainException(
                "INVALID_EQUIPMENT_STATUS",
                "Trạng thái thiết bị không hợp lệ. Chỉ chấp nhận: Sẵn sàng (Available), Đang bảo trì (Maintenance), Hỏng (Broken), Ngừng sử dụng (Decommissioned).",
                400);
        }

        return status;
    }

    private static string ValidateRequiredText(
        string? raw,
        int maxLength,
        string errorCode,
        string emptyMessage,
        string maxLengthMessage)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(errorCode, emptyMessage, 400);
        }

        if (trimmed.Length > maxLength)
        {
            throw new DomainException(errorCode, maxLengthMessage, 400);
        }

        return trimmed;
    }

    private static string? NormalizeOptionalText(
        string? raw,
        int maxLength,
        string errorCode,
        string maxLengthMessage)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainException(errorCode, maxLengthMessage, 400);
        }

        return trimmed;
    }

    private static EquipmentDto MapEquipment(GymEquipment entity) => new(
        entity.Id,
        entity.Code,
        entity.Name,
        entity.Zone,
        entity.Description,
        entity.Status.ToString(),
        entity.Status.ToVietnameseLabel(),
        entity.CreatedAt,
        entity.UpdatedAt);

    private static EquipmentMaintenanceLogDto MapLog(EquipmentMaintenanceLog log, string? actorName) => new(
        log.Id,
        log.EquipmentId,
        log.StatusBefore.ToString(),
        log.StatusBefore.ToVietnameseLabel(),
        log.StatusAfter.ToString(),
        log.StatusAfter.ToVietnameseLabel(),
        log.Note,
        log.ActorId,
        actorName,
        log.CreatedAt);
}

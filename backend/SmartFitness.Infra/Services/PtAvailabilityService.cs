using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class PtAvailabilityService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IPtAvailabilityService
{
    public const int MaxBlockedReasonLength = 256;

    public async Task<IReadOnlyList<PtWeeklyAvailabilityDto>> GetWeeklyAvailabilityAsync(
        Guid ptId,
        CancellationToken ct = default)
    {
        await EnsurePtExistsAsync(ptId, requireActive: false, ct);

        return await dbContext.PtWeeklyAvailabilities
            .AsNoTracking()
            .Where(a => a.PtId == ptId)
            .OrderBy(a => a.DayOfWeek)
            .ThenBy(a => a.StartTime)
            .Select(a => MapAvailability(a))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PtWeeklyAvailabilityDto>> ReplaceWeeklyAvailabilityAsync(
        Guid ptId,
        ReplaceWeeklyAvailabilityRequest request,
        Guid actorId,
        string actorRole,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsurePtExistsAsync(ptId, requireActive: false, ct);

        var items = request.Items ?? [];
        foreach (var item in items)
        {
            if (item.DayOfWeek is < 0 or > 6)
            {
                throw new DomainException(
                    "AVAILABILITY_DAY_INVALID",
                    "Thứ trong tuần phải nằm trong khoảng từ 0 (Chủ nhật) đến 6 (Thứ bảy).",
                    400);
            }

            if (item.EndTime <= item.StartTime)
            {
                throw new DomainException(
                    "AVAILABILITY_TIME_RANGE_INVALID",
                    "Giờ kết thúc khung rảnh phải lớn hơn giờ bắt đầu.",
                    400);
            }
        }

        // Kiểm tra không có hai khung rảnh chồng lấp trên cùng một thứ trong tuần.
        foreach (var group in items.Where(i => i.IsActive).GroupBy(i => i.DayOfWeek))
        {
            var ordered = group.OrderBy(i => i.StartTime).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                if (BookingSlotRules.OverlapsTime(
                        ordered[i - 1].StartTime,
                        ordered[i - 1].EndTime,
                        ordered[i].StartTime,
                        ordered[i].EndTime))
                {
                    throw new DomainException(
                        "AVAILABILITY_OVERLAP",
                        $"Phát hiện hai khung giờ rảnh bị chồng lấp trong {FormatWeekdayVi(group.Key)}.",
                        400);
                }
            }
        }

        var nowUtc = VietnamTime.NowUtc;
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var existing = await dbContext.PtWeeklyAvailabilities
                .Where(a => a.PtId == ptId)
                .ToListAsync(ct);

            if (existing.Count > 0)
            {
                dbContext.PtWeeklyAvailabilities.RemoveRange(existing);
            }

            var newEntities = items
                .OrderBy(i => i.DayOfWeek)
                .ThenBy(i => i.StartTime)
                .Select(i => new PtWeeklyAvailability
                {
                    Id = Guid.NewGuid(),
                    PtId = ptId,
                    DayOfWeek = i.DayOfWeek,
                    StartTime = i.StartTime,
                    EndTime = i.EndTime,
                    IsActive = i.IsActive,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc
                })
                .ToList();

            if (newEntities.Count > 0)
            {
                dbContext.PtWeeklyAvailabilities.AddRange(newEntities);
            }

            await dbContext.SaveChangesAsync(ct);

            await eventLogService.LogAsync(
                actorId: actorId,
                actorRole: actorRole,
                action: "PT_AVAILABILITY_UPDATED",
                entity: "pt_weekly_availabilities",
                entityId: ptId.ToString(),
                metadata: new
                {
                    ptId,
                    windowCount = newEntities.Count,
                    activeCount = newEntities.Count(x => x.IsActive)
                },
                ipAddress: ipAddress,
                ct: ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return newEntities.Select(MapAvailability).ToList();
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
            }
            throw;
        }
    }

    public async Task<IReadOnlyList<PtBlockedSlotDto>> ListBlockedSlotsAsync(
        Guid ptId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        await EnsurePtExistsAsync(ptId, requireActive: false, ct);

        var query = dbContext.PtBlockedSlots
            .AsNoTracking()
            .Where(s => s.PtId == ptId);

        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            query = query.Where(s => s.EndAt > fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            query = query.Where(s => s.StartAt < toUtc);
        }

        return await query
            .OrderBy(s => s.StartAt)
            .Select(s => MapBlockedSlot(s))
            .ToListAsync(ct);
    }

    public async Task<PtBlockedSlotDto> AddBlockedSlotAsync(
        Guid ptId,
        CreateBlockedSlotRequest request,
        Guid actorId,
        string actorRole,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await EnsurePtExistsAsync(ptId, requireActive: false, ct);

        var startUtc = request.StartAt.ToUniversalTime();
        var endUtc = request.EndAt.ToUniversalTime();
        if (endUtc <= startUtc)
        {
            throw new DomainException(
                "BLOCKED_SLOT_RANGE_INVALID",
                "Thời gian kết thúc khung bận phải lớn hơn thời gian bắt đầu.",
                400);
        }

        var trimmedReason = string.IsNullOrWhiteSpace(request.Reason)
            ? null
            : request.Reason.Trim();

        if (trimmedReason is not null && trimmedReason.Length > MaxBlockedReasonLength)
        {
            throw new DomainException(
                "BLOCKED_SLOT_REASON_TOO_LONG",
                "Lý do chặn lịch không được vượt quá 256 ký tự.",
                400);
        }

        var entity = new PtBlockedSlot
        {
            Id = Guid.NewGuid(),
            PtId = ptId,
            StartAt = startUtc,
            EndAt = endUtc,
            Reason = trimmedReason,
            CreatedAt = VietnamTime.NowUtc
        };

        dbContext.PtBlockedSlots.Add(entity);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: actorRole,
            action: "PT_BLOCKED_SLOT_ADDED",
            entity: "pt_blocked_slots",
            entityId: entity.Id.ToString(),
            metadata: new
            {
                ptId,
                startAt = entity.StartAt,
                endAt = entity.EndAt,
                reason = entity.Reason
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapBlockedSlot(entity);
    }

    public async Task DeleteBlockedSlotAsync(
        Guid ptId,
        Guid slotId,
        Guid actorId,
        string actorRole,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var slot = await dbContext.PtBlockedSlots
            .FirstOrDefaultAsync(s => s.Id == slotId && s.PtId == ptId, ct)
            ?? throw new DomainException(
                "BLOCKED_SLOT_NOT_FOUND",
                "Không tìm thấy khung giờ bận cần xóa.",
                404);

        dbContext.PtBlockedSlots.Remove(slot);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: actorId,
            actorRole: actorRole,
            action: "PT_BLOCKED_SLOT_DELETED",
            entity: "pt_blocked_slots",
            entityId: slot.Id.ToString(),
            metadata: new
            {
                ptId,
                startAt = slot.StartAt,
                endAt = slot.EndAt
            },
            ipAddress: ipAddress,
            ct: ct);
    }

    public async Task<PtFreeSlotsResponse> GetFreeSlotsAsync(
        Guid ptId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        if (toDate < fromDate)
        {
            throw new DomainException(
                "DATE_RANGE_INVALID",
                "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.",
                400);
        }

        var totalDays = (toDate.DayNumber - fromDate.DayNumber) + 1;
        if (totalDays > BookingSlotRules.MaxFreeSlotRangeDays)
        {
            throw new DomainException(
                "DATE_RANGE_TOO_LARGE",
                $"Khoảng ngày tra cứu lịch rảnh tối đa là {BookingSlotRules.MaxFreeSlotRangeDays} ngày.",
                400);
        }

        var ptProfile = await EnsurePtExistsAsync(ptId, requireActive: true, ct);
        var (rangeStartUtc, rangeEndUtc) = BookingSlotRules.ToVietnamDayRangeUtc(fromDate, toDate);
        var nowUtc = VietnamTime.NowUtc;

        var availabilities = await dbContext.PtWeeklyAvailabilities
            .AsNoTracking()
            .Where(a => a.PtId == ptId && a.IsActive)
            .ToListAsync(ct);

        var blockedSlots = await dbContext.PtBlockedSlots
            .AsNoTracking()
            .Where(s => s.PtId == ptId && s.StartAt < rangeEndUtc && s.EndAt > rangeStartUtc)
            .ToListAsync(ct);

        var existingBookings = await dbContext.PtBookings
            .AsNoTracking()
            .Where(b =>
                b.PtId == ptId &&
                (b.Status == PtBookingStatus.Pending || b.Status == PtBookingStatus.Approved) &&
                b.StartAt < rangeEndUtc &&
                b.EndAt > rangeStartUtc)
            .ToListAsync(ct);

        var freeSlots = BookingSlotRules.GenerateFreeSlots(
            fromDate,
            toDate,
            nowUtc,
            availabilities,
            blockedSlots,
            existingBookings,
            BookingSlotRules.DefaultSlotStepMinutes);

        return new PtFreeSlotsResponse(
            PtId: ptId,
            PtName: ptProfile.User?.FullName ?? string.Empty,
            SessionRateVnd: ptProfile.SessionRateVnd,
            FromDate: fromDate,
            ToDate: toDate,
            FixedSessionMinutes: BookingSlotRules.FixedSessionMinutes,
            Slots: freeSlots);
    }

    private async Task<PtProfile> EnsurePtExistsAsync(Guid ptId, bool requireActive, CancellationToken ct)
    {
        var profile = await dbContext.PtProfiles
            .AsNoTracking()
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == ptId, ct)
            ?? throw new DomainException("PT_NOT_FOUND", "Không tìm thấy hồ sơ huấn luyện viên.", 404);

        if (profile.User is null || profile.User.Role != UserRole.PT)
        {
            throw new DomainException("PT_NOT_FOUND", "Không tìm thấy tài khoản huấn luyện viên.", 404);
        }

        if (requireActive && (!profile.IsActive || profile.User.IsLocked))
        {
            throw new DomainException(
                "PT_NOT_AVAILABLE",
                "Huấn luyện viên hiện không khả dụng để nhận lịch tập.",
                400);
        }

        return profile;
    }

    private static PtWeeklyAvailabilityDto MapAvailability(PtWeeklyAvailability a) => new(
        Id: a.Id,
        PtId: a.PtId,
        DayOfWeek: a.DayOfWeek,
        StartTime: a.StartTime,
        EndTime: a.EndTime,
        IsActive: a.IsActive,
        CreatedAt: a.CreatedAt,
        UpdatedAt: a.UpdatedAt);

    private static PtBlockedSlotDto MapBlockedSlot(PtBlockedSlot s) => new(
        Id: s.Id,
        PtId: s.PtId,
        StartAt: s.StartAt,
        EndAt: s.EndAt,
        Reason: s.Reason,
        CreatedAt: s.CreatedAt);

    private static string FormatWeekdayVi(int dayOfWeek) => dayOfWeek switch
    {
        0 => "Chủ nhật",
        1 => "Thứ hai",
        2 => "Thứ ba",
        3 => "Thứ tư",
        4 => "Thứ năm",
        5 => "Thứ sáu",
        6 => "Thứ bảy",
        _ => $"Ngày {dayOfWeek}"
    };
}

using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Payroll;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class PtViolationService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : IPtViolationService, IPtViolationRecorder
{
    public const int MaxReasonLength = 500;
    public const int MaxExplanationLength = 1000;

    public async Task RecordAsync(
        Guid ptId,
        Guid? bookingId,
        string violationType,
        string reason,
        DateTimeOffset occurredAtUtc,
        CancellationToken ct = default)
    {
        if (ptId == Guid.Empty)
        {
            throw new DomainException("PT_ID_REQUIRED", "Mã huấn luyện viên không hợp lệ.", 400);
        }

        if (string.IsNullOrWhiteSpace(violationType) ||
            !Enum.TryParse<PtViolationType>(violationType.Trim(), ignoreCase: true, out var parsedType) ||
            !Enum.IsDefined(parsedType))
        {
            throw new DomainException(
                "INVALID_VIOLATION_TYPE",
                "Loại vi phạm huấn luyện viên không hợp lệ.",
                400);
        }

        var trimmedReason = reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedReason))
        {
            throw new DomainException(
                "VIOLATION_REASON_REQUIRED",
                "Bắt buộc phải nhập lý do ghi nhận vi phạm.",
                400);
        }

        if (trimmedReason.Length > MaxReasonLength)
        {
            trimmedReason = trimmedReason[..MaxReasonLength];
        }

        var occurred = occurredAtUtc.ToUniversalTime();
        var points = PtViolationRules.PointsFor(parsedType);

        var entry = new PtViolationLedger
        {
            Id = Guid.NewGuid(),
            PtId = ptId,
            BookingId = bookingId,
            ViolationType = parsedType,
            Points = points,
            Reason = trimmedReason,
            ExplanationDeadlineAt = occurred.AddHours(PtViolationRules.ExplanationWindowHours),
            CreatedAt = occurred
        };

        dbContext.PtViolationLedger.Add(entry);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "PT_VIOLATION_RECORDED",
            entity: "pt_violation_ledger",
            entityId: entry.Id.ToString(),
            metadata: new
            {
                violationId = entry.Id,
                ptId = entry.PtId,
                bookingId = entry.BookingId,
                violationType = entry.ViolationType.ToString(),
                points = entry.Points,
                reason = entry.Reason,
                explanationDeadlineAt = entry.ExplanationDeadlineAt
            },
            ipAddress: null,
            ct: ct);
    }

    public async Task<PtViolationDto> SubmitExplanationAsync(
        Guid ptId,
        Guid violationId,
        string explanation,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmed = explanation?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new DomainException(
                "EXPLANATION_REQUIRED",
                "Vui lòng nhập nội dung giải trình vi phạm.",
                400);
        }

        if (trimmed.Length > MaxExplanationLength)
        {
            throw new DomainException(
                "EXPLANATION_TOO_LONG",
                $"Nội dung giải trình không được vượt quá {MaxExplanationLength} ký tự.",
                400);
        }

        var violation = await dbContext.PtViolationLedger
            .Include(v => v.Pt)
            .Include(v => v.WaivedByUser)
            .FirstOrDefaultAsync(v => v.Id == violationId, ct)
            ?? throw new DomainException("VIOLATION_NOT_FOUND", "Không tìm thấy bản ghi vi phạm.", 404);

        if (violation.PtId != ptId)
        {
            throw new DomainException(
                "VIOLATION_NOT_OWNER",
                "Bạn chỉ có thể gửi giải trình cho vi phạm của chính mình.",
                403);
        }

        if (violation.WaivedAt.HasValue)
        {
            throw new DomainException(
                "VIOLATION_ALREADY_WAIVED",
                "Vi phạm này đã được miễn trừ, không thể gửi giải trình.",
                400);
        }

        var nowUtc = VietnamTime.NowUtc;
        if (nowUtc > violation.ExplanationDeadlineAt)
        {
            throw new DomainException(
                "EXPLANATION_WINDOW_EXPIRED",
                "Đã quá thời hạn 24 giờ để gửi giải trình cho vi phạm này.",
                400);
        }

        violation.Explanation = trimmed;
        violation.ExplanationSubmittedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: ptId,
            actorRole: nameof(UserRole.PT),
            action: "PT_VIOLATION_EXPLAINED",
            entity: "pt_violation_ledger",
            entityId: violation.Id.ToString(),
            metadata: new
            {
                violationId = violation.Id,
                ptId = violation.PtId,
                bookingId = violation.BookingId,
                explanationSubmittedAt = violation.ExplanationSubmittedAt
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapViolation(violation, nowUtc);
    }

    public async Task<PtViolationDto> WaiveViolationAsync(
        Guid adminId,
        Guid violationId,
        string waiveReason,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var trimmed = waiveReason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new DomainException(
                "WAIVE_REASON_REQUIRED",
                "Quản trị viên bắt buộc phải nhập lý do miễn trừ vi phạm.",
                400);
        }

        if (trimmed.Length > MaxReasonLength)
        {
            throw new DomainException(
                "WAIVE_REASON_TOO_LONG",
                $"Lý do miễn trừ không được vượt quá {MaxReasonLength} ký tự.",
                400);
        }

        var violation = await dbContext.PtViolationLedger
            .Include(v => v.Pt)
            .FirstOrDefaultAsync(v => v.Id == violationId, ct)
            ?? throw new DomainException("VIOLATION_NOT_FOUND", "Không tìm thấy bản ghi vi phạm.", 404);

        if (violation.WaivedAt.HasValue)
        {
            throw new DomainException(
                "VIOLATION_ALREADY_WAIVED",
                "Vi phạm này đã được miễn trừ trước đó.",
                409);
        }

        var nowUtc = VietnamTime.NowUtc;
        violation.WaivedByUserId = adminId;
        violation.WaiveReason = trimmed;
        violation.WaivedAt = nowUtc;

        await dbContext.SaveChangesAsync(ct);

        var adminName = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == adminId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct);

        await eventLogService.LogAsync(
            actorId: adminId,
            actorRole: nameof(UserRole.Admin),
            action: "PT_VIOLATION_WAIVED",
            entity: "pt_violation_ledger",
            entityId: violation.Id.ToString(),
            metadata: new
            {
                violationId = violation.Id,
                ptId = violation.PtId,
                bookingId = violation.BookingId,
                violationType = violation.ViolationType.ToString(),
                waivedPoints = violation.Points,
                waiveReason = trimmed,
                waivedAt = nowUtc
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapViolation(violation, nowUtc, adminName);
    }

    public async Task<PtViolationListResponse> ListViolationsAsync(
        Guid? ptId = null,
        string? yearMonth = null,
        CancellationToken ct = default)
    {
        var query = dbContext.PtViolationLedger
            .AsNoTracking()
            .Include(v => v.Pt)
            .Include(v => v.WaivedByUser)
            .AsQueryable();

        if (ptId.HasValue && ptId.Value != Guid.Empty)
        {
            query = query.Where(v => v.PtId == ptId.Value);
        }

        if (!string.IsNullOrWhiteSpace(yearMonth))
        {
            var (startUtc, endUtc) = PtViolationRules.ParseYearMonth(yearMonth);
            query = query.Where(v => v.CreatedAt >= startUtc && v.CreatedAt < endUtc);
        }

        var rows = await query
            .OrderByDescending(v => v.CreatedAt)
            .ToListAsync(ct);

        var nowUtc = VietnamTime.NowUtc;
        var items = rows.Select(v => MapViolation(v, nowUtc)).ToList();

        var summaries = rows
            .GroupBy(v => new { v.PtId, PtName = v.Pt?.FullName ?? string.Empty })
            .Select(g =>
            {
                var activePoints = g.Where(x => !x.WaivedAt.HasValue).Sum(x => x.Points);
                var activeCount = g.Count(x => !x.WaivedAt.HasValue);
                var waivedCount = g.Count(x => x.WaivedAt.HasValue);
                var riskLevel = PtViolationRules.ComputeRiskLevel(activePoints);
                return new PtViolationSummaryDto(
                    PtId: g.Key.PtId,
                    PtName: g.Key.PtName,
                    ActivePoints: activePoints,
                    ActiveCount: activeCount,
                    WaivedCount: waivedCount,
                    RiskLevel: riskLevel,
                    RiskLevelLabel: PtViolationRules.RiskLevelToVietnameseLabel(riskLevel));
            })
            .OrderByDescending(s => s.ActivePoints)
            .ThenBy(s => s.PtName)
            .ToList();

        var totalActivePoints = summaries.Sum(s => s.ActivePoints);
        var highestRisk = summaries
            .Select(s => s.RiskLevel)
            .OrderByDescending(PtViolationRules.RiskRank)
            .FirstOrDefault() ?? PtViolationRules.RiskNormal;

        return new PtViolationListResponse(
            Items: items,
            Summaries: summaries,
            TotalActivePoints: totalActivePoints,
            HighestRiskLevel: highestRisk,
            HighestRiskLevelLabel: PtViolationRules.RiskLevelToVietnameseLabel(highestRisk));
    }

    private static PtViolationDto MapViolation(
        PtViolationLedger v,
        DateTimeOffset nowUtc,
        string? waivedByNameOverride = null) => new(
        Id: v.Id,
        PtId: v.PtId,
        PtName: v.Pt?.FullName ?? string.Empty,
        BookingId: v.BookingId,
        ViolationType: v.ViolationType.ToString(),
        ViolationTypeLabel: v.ViolationType.ToVietnameseLabel(),
        Points: v.Points,
        Reason: v.Reason,
        Explanation: v.Explanation,
        ExplanationSubmittedAt: v.ExplanationSubmittedAt,
        ExplanationDeadlineAt: v.ExplanationDeadlineAt,
        IsExplanationWindowOpen: !v.WaivedAt.HasValue && nowUtc <= v.ExplanationDeadlineAt,
        IsWaived: v.WaivedAt.HasValue,
        WaivedByUserId: v.WaivedByUserId,
        WaivedByUserName: waivedByNameOverride ?? v.WaivedByUser?.FullName,
        WaiveReason: v.WaiveReason,
        WaivedAt: v.WaivedAt,
        CreatedAt: v.CreatedAt);
}

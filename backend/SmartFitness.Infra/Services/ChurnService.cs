using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Admin;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class ChurnService(
    SmartFitnessDbContext dbContext,
    INotificationService notificationService,
    IEventLogService eventLogService,
    TimeProvider? timeProvider = null) : IChurnService
{
    public const int MaxCustomMessageLength = 800;

    internal static readonly JsonSerializerOptions ReasonsJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public static string FormatMaskedCode(Guid memberId) =>
        $"HV-{memberId.ToString("N")[..6].ToUpperInvariant()}";

    internal static IReadOnlyList<ChurnReasonDto> DeserializeReasons(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            var items = JsonSerializer.Deserialize<List<ChurnReasonDto>>(json, ReasonsJsonOptions);
            return items is null
                ? []
                : items.Take(ChurnRuleEngine.MaxTopReasons).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public async Task<ChurnRunResultDto> RunDailyRuleAssessmentAsync(
        DateOnly? date = null,
        CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var assessmentDate = date ?? DateOnly.FromDateTime(VietnamTime.ToVietnamTime(nowUtc).DateTime);
        var window14Start = assessmentDate.AddDays(-13);
        var window7Start = assessmentDate.AddDays(-6);
        var prev7End = assessmentDate.AddDays(-7);

        var activeHvSubscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s =>
                s.Kind == SubscriptionKind.Hv &&
                s.Status == SubscriptionRecordStatus.Active &&
                s.EndAt > nowUtc)
            .Select(s => new { s.MemberId, s.StartAt, s.EndAt })
            .ToListAsync(ct);

        if (activeHvSubscriptions.Count == 0)
        {
            return new ChurnRunResultDto(assessmentDate, 0, 0, 0, 0);
        }

        var memberSubRanges = activeHvSubscriptions
            .GroupBy(s => s.MemberId)
            .ToDictionary(
                g => g.Key,
                g => (
                    MinStartAt: g.Min(x => x.StartAt),
                    MaxEndAt: g.Max(x => x.EndAt)));

        var activeMemberIds = memberSubRanges.Keys.ToList();

        var checkins = await dbContext.CheckinLogs
            .AsNoTracking()
            .Where(c =>
                activeMemberIds.Contains(c.MemberId) &&
                c.Status == CheckinStatus.Success &&
                c.VietnamDate <= assessmentDate)
            .Select(c => new { c.MemberId, c.VietnamDate })
            .ToListAsync(ct);

        var workoutSessions = await dbContext.WorkoutSessions
            .AsNoTracking()
            .Where(w =>
                activeMemberIds.Contains(w.MemberId) &&
                w.VietnamDate <= assessmentDate)
            .Select(w => new { w.MemberId, w.VietnamDate })
            .ToListAsync(ct);

        var checkinsByMember = checkins
            .GroupBy(c => c.MemberId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.VietnamDate).ToList());

        var sessionsByMember = workoutSessions
            .GroupBy(w => w.MemberId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.VietnamDate).ToList());

        var existingByMember = await dbContext.ChurnRiskAssessments
            .Where(a => a.AssessmentDate == assessmentDate && activeMemberIds.Contains(a.MemberId))
            .ToDictionaryAsync(a => a.MemberId, ct);

        var highCount = 0;
        var mediumCount = 0;
        var lowCount = 0;

        foreach (var memberId in activeMemberIds)
        {
            var range = memberSubRanges[memberId];
            var memberCheckins = checkinsByMember.GetValueOrDefault(memberId) ?? [];
            var memberSessions = sessionsByMember.GetValueOrDefault(memberId) ?? [];

            DateOnly? lastActivityDate = null;
            if (memberCheckins.Count > 0)
            {
                lastActivityDate = memberCheckins.Max();
            }

            if (memberSessions.Count > 0)
            {
                var maxSessionDate = memberSessions.Max();
                if (!lastActivityDate.HasValue || maxSessionDate > lastActivityDate.Value)
                {
                    lastActivityDate = maxSessionDate;
                }
            }

            int daysSinceLastActivity;
            if (lastActivityDate.HasValue)
            {
                daysSinceLastActivity = Math.Max(0, assessmentDate.DayNumber - lastActivityDate.Value.DayNumber);
            }
            else
            {
                var startVnDate = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(range.MinStartAt).DateTime);
                daysSinceLastActivity = Math.Max(0, assessmentDate.DayNumber - startVnDate.DayNumber);
            }

            var checkinDateSet = memberCheckins.ToHashSet();
            var last7Count =
                memberCheckins.Where(d => d >= window7Start && d <= assessmentDate).Distinct().Count() +
                memberSessions
                    .Where(d => d >= window7Start && d <= assessmentDate && !checkinDateSet.Contains(d))
                    .Distinct()
                    .Count();

            var prev7Count =
                memberCheckins.Where(d => d >= window14Start && d <= prev7End).Distinct().Count() +
                memberSessions
                    .Where(d => d >= window14Start && d <= prev7End && !checkinDateSet.Contains(d))
                    .Distinct()
                    .Count();

            var expiryVnDate = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(range.MaxEndAt).DateTime);
            var daysUntilExpiry = Math.Max(0, expiryVnDate.DayNumber - assessmentDate.DayNumber);

            var ruleResult = ChurnRuleEngine.Evaluate(new ChurnRuleInput(
                DaysSinceLastActivity: daysSinceLastActivity,
                CheckinsLast7Days: last7Count,
                CheckinsPrev7Days: prev7Count,
                DaysUntilHvExpiry: daysUntilExpiry));

            var topReasonsJson = JsonSerializer.Serialize(ruleResult.TopReasons, ReasonsJsonOptions);

            switch (ruleResult.RiskLevel)
            {
                case ChurnRiskLevel.High:
                    highCount++;
                    break;
                case ChurnRiskLevel.Medium:
                    mediumCount++;
                    break;
                default:
                    lowCount++;
                    break;
            }

            if (existingByMember.TryGetValue(memberId, out var existing))
            {
                existing.Mode = ChurnAssessmentMode.RuleBased;
                existing.RiskScore = ruleResult.RiskScore;
                existing.RiskLevel = ruleResult.RiskLevel;
                existing.DaysSinceLastActivity = daysSinceLastActivity;
                existing.TopReasonsJson = topReasonsJson;
            }
            else
            {
                dbContext.ChurnRiskAssessments.Add(new ChurnRiskAssessment
                {
                    Id = Guid.NewGuid(),
                    MemberId = memberId,
                    AssessmentDate = assessmentDate,
                    Mode = ChurnAssessmentMode.RuleBased,
                    RiskScore = ruleResult.RiskScore,
                    RiskLevel = ruleResult.RiskLevel,
                    DaysSinceLastActivity = daysSinceLastActivity,
                    TopReasonsJson = topReasonsJson,
                    CreatedAt = nowUtc
                });
            }
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "CHURN_RULE_ASSESSMENT_RUN",
            entity: "churn_risk_assessments",
            entityId: assessmentDate.ToString("yyyy-MM-dd"),
            metadata: new
            {
                assessmentDate = assessmentDate.ToString("yyyy-MM-dd"),
                evaluatedMembersCount = activeMemberIds.Count,
                highCount,
                mediumCount,
                lowCount
            },
            ipAddress: null,
            ct: ct);

        return new ChurnRunResultDto(
            AssessmentDate: assessmentDate,
            EvaluatedMembersCount: activeMemberIds.Count,
            HighCount: highCount,
            MediumCount: mediumCount,
            LowCount: lowCount);
    }

    public async Task<ChurnRiskListResponseDto> ListRisksAsync(
        DateOnly? date = null,
        CancellationToken ct = default)
    {
        var targetDate = date;
        if (!targetDate.HasValue)
        {
            targetDate = await dbContext.ChurnRiskAssessments
                .AsNoTracking()
                .Select(a => (DateOnly?)a.AssessmentDate)
                .MaxAsync(ct);

            if (!targetDate.HasValue)
            {
                return new ChurnRiskListResponseDto(null, 0, 0, 0, 0, []);
            }
        }

        var rows = await dbContext.ChurnRiskAssessments
            .AsNoTracking()
            .Where(a => a.AssessmentDate == targetDate.Value)
            .OrderByDescending(a => a.RiskScore)
            .ThenByDescending(a => a.DaysSinceLastActivity)
            .ThenBy(a => a.MemberId)
            .ToListAsync(ct);

        var items = rows.Select(a => new ChurnRiskItemDto(
            Id: a.Id,
            MaskedCode: FormatMaskedCode(a.MemberId),
            AssessmentDate: a.AssessmentDate,
            Mode: a.Mode.ToString(),
            ModeLabel: a.Mode.ToVietnameseLabel(),
            RiskScore: a.RiskScore,
            RiskLevel: a.RiskLevel.ToString(),
            RiskLevelLabel: a.RiskLevel.ToVietnameseLabel(),
            DaysSinceLastActivity: a.DaysSinceLastActivity,
            TopReasons: DeserializeReasons(a.TopReasonsJson),
            AdminApprovedAt: a.AdminApprovedAt,
            AdminApprovedByUserId: a.AdminApprovedByUserId,
            CreatedAt: a.CreatedAt)).ToList();

        return new ChurnRiskListResponseDto(
            AssessmentDate: targetDate.Value,
            TotalCount: items.Count,
            HighCount: rows.Count(r => r.RiskLevel == ChurnRiskLevel.High),
            MediumCount: rows.Count(r => r.RiskLevel == ChurnRiskLevel.Medium),
            LowCount: rows.Count(r => r.RiskLevel == ChurnRiskLevel.Low),
            Items: items);
    }

    public async Task<ChurnRiskDetailDto> GetRiskDetailAsync(
        Guid assessmentId,
        Guid adminId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var assessment = await dbContext.ChurnRiskAssessments
            .AsNoTracking()
            .Include(a => a.Member)
            .FirstOrDefaultAsync(a => a.Id == assessmentId, ct);

        if (assessment is null)
        {
            throw new DomainException(
                "CHURN_ASSESSMENT_NOT_FOUND",
                "Không tìm thấy bản ghi đánh giá nguy cơ bỏ tập.",
                404);
        }

        if (assessment.Member is null)
        {
            throw new DomainException(
                "MEMBER_NOT_FOUND",
                "Không tìm thấy thông tin hội viên tương ứng.",
                404);
        }

        var maskedCode = FormatMaskedCode(assessment.MemberId);

        // Bắt buộc ghi nhật ký kiểm toán khi Quản trị viên mở xem thông tin định danh (BR-29).
        // Không lưu PII thô (họ tên, email, số điện thoại) trong metadata của event_logs.
        await eventLogService.LogAsync(
            actorId: adminId,
            actorRole: "Admin",
            action: "CHURN_DETAIL_VIEWED",
            entity: "churn_risk_assessments",
            entityId: assessment.Id.ToString("D"),
            metadata: new
            {
                assessmentId = assessment.Id,
                memberId = assessment.MemberId,
                maskedCode,
                assessmentDate = assessment.AssessmentDate.ToString("yyyy-MM-dd"),
                riskLevel = assessment.RiskLevel.ToString(),
                riskScore = assessment.RiskScore
            },
            ipAddress: ipAddress,
            ct: ct);

        return new ChurnRiskDetailDto(
            Id: assessment.Id,
            MemberId: assessment.MemberId,
            MaskedCode: maskedCode,
            FullName: assessment.Member.FullName,
            Email: assessment.Member.Email,
            Phone: assessment.Member.Phone,
            AssessmentDate: assessment.AssessmentDate,
            Mode: assessment.Mode.ToString(),
            ModeLabel: assessment.Mode.ToVietnameseLabel(),
            RiskScore: assessment.RiskScore,
            RiskLevel: assessment.RiskLevel.ToString(),
            RiskLevelLabel: assessment.RiskLevel.ToVietnameseLabel(),
            DaysSinceLastActivity: assessment.DaysSinceLastActivity,
            TopReasons: DeserializeReasons(assessment.TopReasonsJson),
            AdminApprovedAt: assessment.AdminApprovedAt,
            AdminApprovedByUserId: assessment.AdminApprovedByUserId,
            CreatedAt: assessment.CreatedAt);
    }

    public async Task<ApproveRetentionResponseDto> ApproveAndNotifyRetentionAsync(
        Guid assessmentId,
        Guid adminId,
        string? customMessage,
        CancellationToken ct = default)
    {
        var assessment = await dbContext.ChurnRiskAssessments
            .FirstOrDefaultAsync(a => a.Id == assessmentId, ct);

        if (assessment is null)
        {
            throw new DomainException(
                "CHURN_ASSESSMENT_NOT_FOUND",
                "Không tìm thấy bản ghi đánh giá nguy cơ bỏ tập.",
                404);
        }

        var normalizedCustom = customMessage?.Trim();
        if (!string.IsNullOrEmpty(normalizedCustom) && normalizedCustom.Length > MaxCustomMessageLength)
        {
            throw new DomainException(
                "RETENTION_MESSAGE_TOO_LONG",
                $"Lời nhắn giữ chân không được vượt quá {MaxCustomMessageLength} ký tự.",
                400);
        }

        var title = "Smart Fitness luôn đồng hành cùng bạn!";
        var body = string.IsNullOrEmpty(normalizedCustom)
            ? $"Chúng tôi nhận thấy bạn đã tạm nghỉ {assessment.DaysSinceLastActivity} ngày. Hãy quay lại phòng tập hoặc liên hệ PT để điều chỉnh lịch tập phù hợp với bạn nhé!"
            : normalizedCustom;

        var note =
            $"Phê duyệt từ đánh giá nguy cơ ngày {VietnamTime.FormatDate(assessment.AssessmentDate)} (điểm {assessment.RiskScore:0}).";

        // Gửi thông báo giữ chân trước để tôn trọng giới hạn 1 thông báo / 7 ngày (429 RETENTION_RATE_LIMITED)
        // trước khi cập nhật trạng thái phê duyệt.
        var notification = await notificationService.DispatchRetentionNotificationAsync(
            memberId: assessment.MemberId,
            title: title,
            body: body,
            approvedByUserId: adminId,
            note: note,
            ct: ct);

        var approvedAt = UtcNow;
        assessment.AdminApprovedAt = approvedAt;
        assessment.AdminApprovedByUserId = adminId;
        await dbContext.SaveChangesAsync(ct);

        return new ApproveRetentionResponseDto(
            AssessmentId: assessment.Id,
            AdminApprovedAt: approvedAt,
            AdminApprovedByUserId: adminId,
            NotificationId: notification.Id,
            MessageVi: "Đã phê duyệt và gửi thông báo giữ chân cho hội viên.");
    }

    public async Task<ChurnMlGateStatusDto> GetMlGateStatusAsync(CancellationToken ct = default)
    {
        var nowUtc = UtcNow;

        var hvSubscriptions = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s => s.Kind == SubscriptionKind.Hv)
            .Select(s => new { s.MemberId, s.Status, s.StartAt, s.EndAt })
            .ToListAsync(ct);

        var distinctMembers = hvSubscriptions
            .Select(s => s.MemberId)
            .Distinct()
            .Count();

        DateTimeOffset? earliestAt = hvSubscriptions.Count > 0
            ? hvSubscriptions.Min(s => s.StartAt)
            : null;

        var earliestCheckin = await dbContext.CheckinLogs
            .AsNoTracking()
            .Select(c => (DateTimeOffset?)c.CheckedInAt)
            .MinAsync(ct);
        if (earliestCheckin.HasValue && (!earliestAt.HasValue || earliestCheckin.Value < earliestAt.Value))
        {
            earliestAt = earliestCheckin.Value;
        }

        var earliestPaidInvoice = await dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Status == InvoiceStatus.Paid && i.PaidAt != null)
            .Select(i => i.PaidAt)
            .MinAsync(ct);
        if (earliestPaidInvoice.HasValue && (!earliestAt.HasValue || earliestPaidInvoice.Value < earliestAt.Value))
        {
            earliestAt = earliestPaidInvoice.Value;
        }

        var monthsOfData = earliestAt.HasValue
            ? ComputeFullMonthsBetween(earliestAt.Value, nowUtc)
            : 0;

        var churnSampleCount = hvSubscriptions
            .GroupBy(s => s.MemberId)
            .Count(g =>
                g.Any(s => s.Status == SubscriptionRecordStatus.Expired || s.EndAt < nowUtc) &&
                !g.Any(s => s.Status == SubscriptionRecordStatus.Active && s.EndAt > nowUtc) &&
                !g.Any(s => s.Status == SubscriptionRecordStatus.Frozen));

        var metrics = new ChurnMlGateMetrics(
            MonthsOfData: monthsOfData,
            DistinctMembers: distinctMembers,
            ChurnSampleCount: churnSampleCount,
            LatestAuc: null,
            LatestRecall: null,
            LatestPrecision: null,
            LatestFprGap: null);

        return ChurnMlGateEvaluator.Evaluate(metrics, nowUtc);
    }

    private static int ComputeFullMonthsBetween(DateTimeOffset startUtc, DateTimeOffset endUtc)
    {
        if (endUtc <= startUtc)
        {
            return 0;
        }

        var startVn = VietnamTime.ToVietnamTime(startUtc).DateTime;
        var endVn = VietnamTime.ToVietnamTime(endUtc).DateTime;

        var months = ((endVn.Year - startVn.Year) * 12) + endVn.Month - startVn.Month;
        if (endVn.Day < startVn.Day)
        {
            months--;
        }

        return Math.Max(0, months);
    }
}

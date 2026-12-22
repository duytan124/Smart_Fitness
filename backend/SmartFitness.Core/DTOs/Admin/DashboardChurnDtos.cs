namespace SmartFitness.Core.DTOs.Admin;

public sealed record DailyRevenuePointDto(
    DateOnly Date,
    string DateLabel,
    decimal TotalRevenueVnd,
    decimal VnPayRevenueVnd,
    decimal CashRevenueVnd,
    int PaidInvoicesCount);

public sealed record PeakHourDensityDto(
    int Hour,
    string HourLabel,
    int CheckinCount);

public sealed record ChurnRiskDistributionDto(
    int LowCount,
    int MediumCount,
    int HighCount,
    DateOnly? AssessmentDate);

public sealed record AdminDashboardKpiDto(
    DateOnly FromDate,
    DateOnly ToDate,
    decimal TotalRevenueVnd,
    decimal VnPayRevenueVnd,
    decimal CashRevenueVnd,
    int PaidInvoicesCount,
    int TotalDistinctPayingMembers,
    int RenewedMembersCount,
    decimal RenewalRatePercent,
    int TotalCheckinsInRange,
    IReadOnlyList<DailyRevenuePointDto> DailyRevenues,
    IReadOnlyList<PeakHourDensityDto> PeakHours,
    ChurnRiskDistributionDto ChurnDistribution);

public sealed record ReportExportResult(
    byte[] Content,
    string ContentType,
    string FileName);

public sealed record ChurnReasonDto(
    string Code,
    string LabelVi,
    int Weight);

public sealed record ChurnRiskItemDto(
    Guid Id,
    string MaskedCode,
    DateOnly AssessmentDate,
    string Mode,
    string ModeLabel,
    decimal RiskScore,
    string RiskLevel,
    string RiskLevelLabel,
    int DaysSinceLastActivity,
    IReadOnlyList<ChurnReasonDto> TopReasons,
    DateTimeOffset? AdminApprovedAt,
    Guid? AdminApprovedByUserId,
    DateTimeOffset CreatedAt);

public sealed record ChurnRiskListResponseDto(
    DateOnly? AssessmentDate,
    int TotalCount,
    int HighCount,
    int MediumCount,
    int LowCount,
    IReadOnlyList<ChurnRiskItemDto> Items);

public sealed record ChurnRiskDetailDto(
    Guid Id,
    Guid MemberId,
    string MaskedCode,
    string FullName,
    string? Email,
    string? Phone,
    DateOnly AssessmentDate,
    string Mode,
    string ModeLabel,
    decimal RiskScore,
    string RiskLevel,
    string RiskLevelLabel,
    int DaysSinceLastActivity,
    IReadOnlyList<ChurnReasonDto> TopReasons,
    DateTimeOffset? AdminApprovedAt,
    Guid? AdminApprovedByUserId,
    DateTimeOffset CreatedAt);

public sealed record ChurnRunResultDto(
    DateOnly AssessmentDate,
    int EvaluatedMembersCount,
    int HighCount,
    int MediumCount,
    int LowCount);

public sealed record ChurnRunRequest(DateOnly? Date = null);

public sealed record ApproveRetentionRequest(string? CustomMessage = null);

public sealed record ApproveRetentionResponseDto(
    Guid AssessmentId,
    DateTimeOffset AdminApprovedAt,
    Guid AdminApprovedByUserId,
    long NotificationId,
    string MessageVi);

public sealed record ChurnMlGateCriterionDto(
    string Key,
    string Label,
    string Threshold,
    string ActualDisplay,
    bool Passed,
    string Note);

public sealed record ChurnMlGateStatusDto(
    bool IsEligible,
    string CurrentMode,
    string CurrentModeLabel,
    string MessageVi,
    int MonthsOfData,
    int DistinctMembers,
    int ChurnSampleCount,
    decimal? LatestAuc,
    decimal? LatestRecall,
    decimal? LatestPrecision,
    decimal? LatestFprGap,
    DateTimeOffset EvaluatedAt,
    IReadOnlyList<ChurnMlGateCriterionDto> Criteria);

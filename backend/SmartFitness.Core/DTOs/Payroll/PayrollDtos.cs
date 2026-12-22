namespace SmartFitness.Core.DTOs.Payroll;

public sealed record GeneratePayrollRequest(
    string YearMonth);

public sealed record AddAdjustmentRequest(
    Guid PtId,
    string TargetYearMonth,
    decimal AmountVnd,
    string Description);

public sealed record ExplainViolationRequest(
    string Explanation);

public sealed record WaiveViolationRequest(
    string WaiveReason);

public sealed record PayrollLineDto(
    Guid Id,
    string Kind,
    string KindLabel,
    Guid? BookingId,
    Guid? InvoiceId,
    decimal AmountVnd,
    string Description,
    DateTimeOffset CreatedAt);

public sealed record PayrollPeriodDto(
    Guid Id,
    Guid PtId,
    string PtName,
    string? PtEmail,
    string YearMonth,
    decimal BaseSalaryVnd,
    int PayableSessionsCount,
    decimal SessionPayVnd,
    decimal CommissionVnd,
    decimal AdjustmentVnd,
    decimal TotalVnd,
    string Status,
    string StatusLabel,
    DateTimeOffset? LockedAt,
    Guid? LockedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<PayrollLineDto> Lines);

public sealed record PtViolationDto(
    Guid Id,
    Guid PtId,
    string PtName,
    Guid? BookingId,
    string ViolationType,
    string ViolationTypeLabel,
    decimal Points,
    string Reason,
    string? Explanation,
    DateTimeOffset? ExplanationSubmittedAt,
    DateTimeOffset ExplanationDeadlineAt,
    bool IsExplanationWindowOpen,
    bool IsWaived,
    Guid? WaivedByUserId,
    string? WaivedByUserName,
    string? WaiveReason,
    DateTimeOffset? WaivedAt,
    DateTimeOffset CreatedAt);

public sealed record PtViolationSummaryDto(
    Guid PtId,
    string PtName,
    decimal ActivePoints,
    int ActiveCount,
    int WaivedCount,
    string RiskLevel,
    string RiskLevelLabel);

public sealed record PtViolationListResponse(
    IReadOnlyList<PtViolationDto> Items,
    IReadOnlyList<PtViolationSummaryDto> Summaries,
    decimal TotalActivePoints,
    string HighestRiskLevel,
    string HighestRiskLevelLabel);

namespace SmartFitness.Core.DTOs.Profiles;

public sealed record CreateStaffRequest(
    string FullName,
    string? Email,
    string? Phone,
    string Password,
    string? EmployeeCode,
    DateOnly? HiredAt);

public sealed record UpdateStaffRequest(
    string? FullName,
    DateOnly? HiredAt,
    bool? IsActive);

public sealed record StaffSummaryDto(
    Guid UserId,
    string FullName,
    string? Email,
    string? Phone,
    string EmployeeCode,
    DateOnly HiredAt,
    bool IsActive,
    bool IsLocked,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreatePtRequest(
    string FullName,
    string? Email,
    string? Phone,
    string Password,
    string Tier,
    decimal BaseSalaryVnd,
    decimal SessionRateVnd,
    decimal? CommissionPercent,
    string? Bio);

public sealed record UpdatePtRequest(
    string? FullName,
    string? Tier,
    decimal? BaseSalaryVnd,
    decimal? SessionRateVnd,
    decimal? CommissionPercent,
    string? Bio,
    bool? IsActive);

public sealed record PtSummaryDto(
    Guid UserId,
    string FullName,
    string? Email,
    string? Phone,
    string Tier,
    decimal BaseSalaryVnd,
    decimal SessionRateVnd,
    decimal CommissionPercent,
    string? Bio,
    bool IsActive,
    bool IsLocked,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Thông tin PT công khai cho hội viên lựa chọn (không bao gồm lương, đơn giá hay hoa hồng).
/// </summary>
public sealed record PublicPtDto(
    Guid Id,
    string FullName,
    string Tier,
    string? Bio,
    bool IsActive);

public sealed record InjuryCatalogItemDto(
    string Code,
    string LabelVi,
    string DescriptionVi);

public sealed record BodyMeasurementDto(
    Guid Id,
    Guid MemberId,
    decimal HeightCm,
    decimal WeightKg,
    decimal Bmi,
    decimal? ReeKcal,
    decimal? TdeeKcal,
    bool IsUnder18,
    string FormulaVersion,
    DateTimeOffset MeasuredAt);

public sealed record AddBodyMeasurementRequest(
    decimal HeightCm,
    decimal WeightKg,
    DateTimeOffset? MeasuredAt);

public sealed record MemberInjuryDto(
    Guid Id,
    Guid MemberId,
    string InjuryCode,
    string InjuryLabelVi,
    string Severity,
    string? Note,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AddInjuryRequest(
    string InjuryCode,
    string Severity,
    string? Note);

public sealed record UpdateInjuryRequest(
    string? Severity,
    string? Note,
    bool? IsActive);

public sealed record UpdateMemberProfileRequest(
    DateOnly? DateOfBirth,
    string? Gender,
    decimal? HeightCm,
    decimal? WeightKg,
    string? ActivityLevel,
    string? Goal);

public sealed record MemberProfileDto(
    Guid UserId,
    string FullName,
    string? Email,
    string? Phone,
    DateOnly? DateOfBirth,
    string? Gender,
    decimal? HeightCm,
    decimal? WeightKg,
    string ActivityLevel,
    string Goal,
    bool HasActiveInjuryAlert,
    bool IsUnder18,
    int? AgeYears,
    BodyMeasurementDto? LatestMeasurement,
    IReadOnlyList<MemberInjuryDto> ActiveInjuries,
    DateTimeOffset UpdatedAt);

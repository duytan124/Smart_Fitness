namespace SmartFitness.Core.DTOs.Checkin;

public sealed record QrTokenResponse(
    string Token,
    string ShortCode,
    DateTimeOffset ExpiresAt,
    int TtlSeconds);

public sealed record VerifyQrCheckinRequest(
    string TokenOrCode);

public sealed record CheckinVerifyResult(
    bool Allowed,
    string Status,
    string Code,
    string Message,
    Guid? MemberId,
    string? MemberName,
    DateTimeOffset? MembershipEndAt,
    bool IsFirstCheckinToday,
    DateTimeOffset CheckedInAt);

public sealed record CheckinLogDto(
    Guid Id,
    Guid MemberId,
    string MemberName,
    string Method,
    Guid? StaffId,
    string? StaffName,
    string Status,
    string? RejectReason,
    bool IsFirstCheckinToday,
    DateOnly VietnamDate,
    DateTimeOffset CheckedInAt);

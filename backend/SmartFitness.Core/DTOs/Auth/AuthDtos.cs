namespace SmartFitness.Core.DTOs.Auth;

public sealed record RegisterRequest(
    string? Email,
    string? Phone,
    string Password,
    string FullName);

public sealed record LoginRequest(
    string Identifier,
    string Password);

public sealed record RefreshTokenRequest(
    string RefreshToken);

public sealed record LogoutRequest(
    string? RefreshToken);

public sealed record ForgotPasswordRequest(
    string Identifier);

public sealed record ResetPasswordRequest(
    string Identifier,
    string Otp,
    string NewPassword);

public sealed record UserInfoDto(
    Guid Id,
    string FullName,
    string? Email,
    string? Phone,
    string Role,
    bool IsLocked,
    string? LockedReason,
    DateTimeOffset? LockedAt,
    DateTimeOffset CreatedAt);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    UserInfoDto User);

public sealed record LockMemberRequest(
    string Reason);

public sealed record MemberSummaryDto(
    Guid Id,
    string FullName,
    string? Email,
    string? Phone,
    bool IsLocked,
    string? LockedReason,
    DateTimeOffset? LockedAt,
    DateTimeOffset CreatedAt);

public sealed record MessageResponse(
    string Message);

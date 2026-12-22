using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;

namespace SmartFitness.Core.Interfaces;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(
        RegisterRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<AuthResponse> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<AuthResponse> RefreshAsync(
        RefreshTokenRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task LogoutAsync(
        LogoutRequest request,
        Guid? actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MessageResponse> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MessageResponse> ResetPasswordAsync(
        ResetPasswordRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<UserInfoDto> GetMeAsync(
        Guid userId,
        CancellationToken ct = default);
}

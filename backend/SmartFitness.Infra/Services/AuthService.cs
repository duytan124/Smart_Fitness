using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class AuthService(
    SmartFitnessDbContext dbContext,
    IJwtTokenService jwtTokenService,
    IEventLogService eventLogService,
    IEmailSender emailSender,
    IUserLockCache userLockCache,
    IPlanPromotionService? planPromotionService = null) : IAuthService
{
    private const int BcryptWorkFactor = 11;
    private const int MinPasswordLength = 8;
    private const int RefreshTokenDays = 7;
    private const int OtpExpiryMinutes = 10;
    private const int MaxOtpAttempts = 5;

    private const string ForgotPasswordResponseMessage =
        "Nếu tài khoản tồn tại trong hệ thống, mã xác thực OTP gồm 6 chữ số đã được gửi và có hiệu lực trong 10 phút.";

    public async Task<AuthResponse> RegisterAsync(
        RegisterRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var fullName = request.FullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("INVALID_FULL_NAME", "Vui lòng nhập họ và tên.", 400);
        }

        if (fullName.Length > 150)
        {
            throw new DomainException("INVALID_FULL_NAME", "Họ và tên không được vượt quá 150 ký tự.", 400);
        }

        var email = NormalizeEmail(request.Email);
        var phone = NormalizePhone(request.Phone);

        if (email is null && phone is null)
        {
            throw new DomainException(
                "IDENTIFIER_REQUIRED",
                "Vui lòng cung cấp ít nhất email hoặc số điện thoại.",
                400);
        }

        if (email is not null && !IsValidEmailFormat(email))
        {
            throw new DomainException("INVALID_EMAIL", "Địa chỉ email không hợp lệ.", 400);
        }

        if (phone is not null && phone.Length > 32)
        {
            throw new DomainException("INVALID_PHONE", "Số điện thoại không hợp lệ.", 400);
        }

        if (string.IsNullOrEmpty(request.Password) || request.Password.Length < MinPasswordLength)
        {
            throw new DomainException(
                "WEAK_PASSWORD",
                $"Mật khẩu phải có ít nhất {MinPasswordLength} ký tự.",
                400);
        }

        if (email is not null && await dbContext.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new DomainException("EMAIL_EXISTS", "Email đã được sử dụng.", 409);
        }

        if (phone is not null && await dbContext.Users.AnyAsync(u => u.Phone == phone, ct))
        {
            throw new DomainException("PHONE_EXISTS", "Số điện thoại đã được sử dụng.", 409);
        }

        var nowUtc = VietnamTime.NowUtc;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            Phone = phone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: BcryptWorkFactor),
            FullName = fullName,
            Role = UserRole.Member,
            IsLocked = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        dbContext.Users.Add(user);

        var (refreshTokenEntity, rawRefreshToken) = CreateRefreshTokenEntity(user.Id, Guid.NewGuid(), nowUtc);
        dbContext.RefreshTokens.Add(refreshTokenEntity);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (email is not null && await dbContext.Users.AnyAsync(u => u.Email == email, ct))
            {
                throw new DomainException("EMAIL_EXISTS", "Email đã được sử dụng.", 409);
            }

            if (phone is not null && await dbContext.Users.AnyAsync(u => u.Phone == phone, ct))
            {
                throw new DomainException("PHONE_EXISTS", "Số điện thoại đã được sử dụng.", 409);
            }

            throw;
        }

        await userLockCache.SetUserLockedAsync(user.Id, false, ct);

        if (planPromotionService is not null)
        {
            await planPromotionService.DistributeActiveVouchersToMemberAsync(user.Id, ct);
        }

        await eventLogService.LogAsync(
            actorId: user.Id,
            actorRole: user.Role.ToString(),
            action: "AUTH_REGISTER",
            entity: "User",
            entityId: user.Id.ToString(),
            metadata: new
            {
                email = user.Email,
                phone = user.Phone,
                role = user.Role.ToString()
            },
            ipAddress: ipAddress,
            ct: ct);

        return BuildAuthResponse(user, rawRefreshToken, refreshTokenEntity.ExpiresAt);
    }

    public async Task<AuthResponse> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Identifier) || string.IsNullOrEmpty(request.Password))
        {
            throw new DomainException(
                "MISSING_CREDENTIALS",
                "Vui lòng nhập email hoặc số điện thoại cùng mật khẩu.",
                400);
        }

        var user = await FindUserByIdentifierAsync(request.Identifier, ct);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            await eventLogService.LogAsync(
                actorId: user?.Id,
                actorRole: user?.Role.ToString(),
                action: "AUTH_LOGIN_FAILED",
                entity: "User",
                entityId: user?.Id.ToString(),
                metadata: new
                {
                    identifier = request.Identifier.Trim(),
                    reason = "Thông tin đăng nhập không chính xác"
                },
                ipAddress: ipAddress,
                ct: ct);

            throw new DomainException(
                "INVALID_CREDENTIALS",
                "Thông tin đăng nhập không chính xác.",
                401);
        }

        var (isLockedOrInactive, lockedMessage) = await CheckUserLockedOrInactiveAsync(user, ct);
        if (isLockedOrInactive)
        {
            await userLockCache.SetUserLockedAsync(user.Id, true, ct);

            await eventLogService.LogAsync(
                actorId: user.Id,
                actorRole: user.Role.ToString(),
                action: "AUTH_LOGIN_BLOCKED_LOCKED",
                entity: "User",
                entityId: user.Id.ToString(),
                metadata: new
                {
                    reason = user.LockedReason ?? lockedMessage
                },
                ipAddress: ipAddress,
                ct: ct);

            throw new DomainException("ACCOUNT_LOCKED", lockedMessage, 403);
        }

        var nowUtc = VietnamTime.NowUtc;
        var (refreshTokenEntity, rawRefreshToken) = CreateRefreshTokenEntity(user.Id, Guid.NewGuid(), nowUtc);
        dbContext.RefreshTokens.Add(refreshTokenEntity);
        await dbContext.SaveChangesAsync(ct);

        await userLockCache.SetUserLockedAsync(user.Id, false, ct);

        if (planPromotionService is not null)
        {
            await planPromotionService.DistributeActiveVouchersToMemberAsync(user.Id, ct);
        }

        await eventLogService.LogAsync(
            actorId: user.Id,
            actorRole: user.Role.ToString(),
            action: "AUTH_LOGIN_SUCCESS",
            entity: "User",
            entityId: user.Id.ToString(),
            metadata: new
            {
                role = user.Role.ToString()
            },
            ipAddress: ipAddress,
            ct: ct);

        return BuildAuthResponse(user, rawRefreshToken, refreshTokenEntity.ExpiresAt);
    }

    public async Task<AuthResponse> RefreshAsync(
        RefreshTokenRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new DomainException(
                "INVALID_REFRESH_TOKEN",
                "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.",
                401);
        }

        var tokenHash = jwtTokenService.HashToken(request.RefreshToken.Trim());
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            if (isRelational)
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM refresh_tokens WHERE token_hash = {tokenHash} FOR UPDATE",
                    ct);
            }

            var storedToken = await dbContext.RefreshTokens
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

            if (storedToken is null || storedToken.User is null)
            {
                throw new DomainException(
                    "INVALID_REFRESH_TOKEN",
                    "Phiên đăng nhập không hợp lệ. Vui lòng đăng nhập lại.",
                    401);
            }

            var nowUtc = VietnamTime.NowUtc;

            if (storedToken.RevokedAt is not null)
            {
                var familyTokens = await dbContext.RefreshTokens
                    .Where(t => t.FamilyId == storedToken.FamilyId && t.RevokedAt == null)
                    .ToListAsync(ct);

                foreach (var activeToken in familyTokens)
                {
                    activeToken.RevokedAt = nowUtc;
                }

                await dbContext.SaveChangesAsync(ct);

                await eventLogService.LogAsync(
                    actorId: storedToken.UserId,
                    actorRole: storedToken.User.Role.ToString(),
                    action: "AUTH_REFRESH_TOKEN_REUSE_DETECTED",
                    entity: "RefreshToken",
                    entityId: storedToken.FamilyId.ToString(),
                    metadata: new
                    {
                        familyId = storedToken.FamilyId,
                        revokedCount = familyTokens.Count
                    },
                    ipAddress: ipAddress,
                    ct: ct);

                if (transaction is not null)
                {
                    await transaction.CommitAsync(ct);
                }

                throw new DomainException(
                    "REFRESH_TOKEN_REUSED",
                    "Phát hiện phiên đăng nhập bất thường. Vui lòng đăng nhập lại để đảm bảo an toàn.",
                    401);
            }

            if (storedToken.ExpiresAt <= nowUtc)
            {
                throw new DomainException(
                    "REFRESH_TOKEN_EXPIRED",
                    "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.",
                    401);
            }

            var (isLockedOrInactive, lockedMessage) = await CheckUserLockedOrInactiveAsync(storedToken.User, ct);
            if (isLockedOrInactive)
            {
                await userLockCache.SetUserLockedAsync(storedToken.UserId, true, ct);
                throw new DomainException("ACCOUNT_LOCKED", lockedMessage, 403);
            }

            var (newTokenEntity, newRawRefreshToken) = CreateRefreshTokenEntity(
                storedToken.UserId,
                storedToken.FamilyId,
                nowUtc);

            storedToken.RevokedAt = nowUtc;
            storedToken.ReplacedByTokenId = newTokenEntity.Id;
            dbContext.RefreshTokens.Add(newTokenEntity);

            await dbContext.SaveChangesAsync(ct);

            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return BuildAuthResponse(storedToken.User, newRawRefreshToken, newTokenEntity.ExpiresAt);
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

    public async Task LogoutAsync(
        LogoutRequest request,
        Guid? actorId,
        string? actorRole,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return;
        }

        var tokenHash = jwtTokenService.HashToken(request.RefreshToken.Trim());
        var storedToken = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (storedToken is null)
        {
            return;
        }

        if (storedToken.RevokedAt is null)
        {
            storedToken.RevokedAt = VietnamTime.NowUtc;
            await dbContext.SaveChangesAsync(ct);
        }

        await eventLogService.LogAsync(
            actorId: actorId ?? storedToken.UserId,
            actorRole: actorRole,
            action: "AUTH_LOGOUT",
            entity: "User",
            entityId: storedToken.UserId.ToString(),
            metadata: new
            {
                familyId = storedToken.FamilyId
            },
            ipAddress: ipAddress,
            ct: ct);
    }

    public async Task<MessageResponse> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Identifier))
        {
            throw new DomainException(
                "IDENTIFIER_REQUIRED",
                "Vui lòng nhập email hoặc số điện thoại.",
                400);
        }

        var user = await FindUserByIdentifierAsync(request.Identifier, ct);
        if (user is not null && !string.IsNullOrWhiteSpace(user.Email) && IsValidEmailFormat(user.Email))
        {
            var (isLockedOrInactive, _) = await CheckUserLockedOrInactiveAsync(user, ct);
            var nowUtc = VietnamTime.NowUtc;
            var recentOtpSent = !isLockedOrInactive && await dbContext.PasswordResetOtps
                .AsNoTracking()
                .AnyAsync(o =>
                    o.UserId == user.Id &&
                    o.UsedAt == null &&
                    o.CreatedAt > nowUtc.AddSeconds(-60), ct);

            if (!isLockedOrInactive && !recentOtpSent)
            {
                var otp = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

                var otpRecord = new PasswordResetOtp
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    OtpHash = jwtTokenService.HashToken(otp),
                    ExpiresAt = nowUtc.AddMinutes(OtpExpiryMinutes),
                    AttemptCount = 0,
                    CreatedAt = nowUtc
                };

                dbContext.PasswordResetOtps.Add(otpRecord);
                await dbContext.SaveChangesAsync(ct);

                await emailSender.SendAsync(
                    to: user.Email,
                    subject: "Smart Fitness - Mã OTP đặt lại mật khẩu",
                    body: $"Xin chào {user.FullName},\n\nMã OTP đặt lại mật khẩu của bạn là: {otp}\nMã có hiệu lực trong {OtpExpiryMinutes} phút. Vui lòng không chia sẻ mã này cho bất kỳ ai.",
                    ct: ct);

                await eventLogService.LogAsync(
                    actorId: user.Id,
                    actorRole: user.Role.ToString(),
                    action: "AUTH_FORGOT_PASSWORD_REQUESTED",
                    entity: "User",
                    entityId: user.Id.ToString(),
                    metadata: new
                    {
                        channel = "email"
                    },
                    ipAddress: ipAddress,
                    ct: ct);
            }
        }

        return new MessageResponse(ForgotPasswordResponseMessage);
    }

    public async Task<MessageResponse> ResetPasswordAsync(
        ResetPasswordRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Identifier))
        {
            throw new DomainException(
                "IDENTIFIER_REQUIRED",
                "Vui lòng nhập email hoặc số điện thoại.",
                400);
        }

        var otpInput = request.Otp?.Trim() ?? string.Empty;
        if (otpInput.Length != 6 || !otpInput.All(char.IsAsciiDigit))
        {
            throw new DomainException(
                "INVALID_OTP_FORMAT",
                "Mã OTP phải gồm đúng 6 chữ số.",
                400);
        }

        if (string.IsNullOrEmpty(request.NewPassword) || request.NewPassword.Length < MinPasswordLength)
        {
            throw new DomainException(
                "WEAK_PASSWORD",
                $"Mật khẩu mới phải có ít nhất {MinPasswordLength} ký tự.",
                400);
        }

        var user = await FindUserByIdentifierAsync(request.Identifier, ct);
        if (user is null)
        {
            throw new DomainException(
                "OTP_INVALID_OR_EXPIRED",
                "Mã OTP không hợp lệ hoặc đã hết hạn.",
                400);
        }

        var (isLockedOrInactive, lockedMessage) = await CheckUserLockedOrInactiveAsync(user, ct);
        if (isLockedOrInactive)
        {
            await userLockCache.SetUserLockedAsync(user.Id, true, ct);
            throw new DomainException("ACCOUNT_LOCKED", lockedMessage, 403);
        }

        var nowUtc = VietnamTime.NowUtc;
        var otpRecord = await dbContext.PasswordResetOtps
            .Where(o => o.UserId == user.Id && o.UsedAt == null)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (otpRecord is null || otpRecord.ExpiresAt <= nowUtc)
        {
            throw new DomainException(
                "OTP_INVALID_OR_EXPIRED",
                "Mã OTP không hợp lệ hoặc đã hết hạn.",
                400);
        }

        if (otpRecord.AttemptCount >= MaxOtpAttempts)
        {
            throw new DomainException(
                "OTP_ATTEMPTS_EXCEEDED",
                "Mã OTP đã vượt quá số lần thử cho phép. Vui lòng yêu cầu mã mới.",
                400);
        }

        var expectedHashBytes = Encoding.UTF8.GetBytes(otpRecord.OtpHash);
        var providedHashBytes = Encoding.UTF8.GetBytes(jwtTokenService.HashToken(otpInput));

        if (!CryptographicOperations.FixedTimeEquals(expectedHashBytes, providedHashBytes))
        {
            otpRecord.AttemptCount += 1;
            await dbContext.SaveChangesAsync(ct);

            if (otpRecord.AttemptCount >= MaxOtpAttempts)
            {
                throw new DomainException(
                    "OTP_ATTEMPTS_EXCEEDED",
                    "Mã OTP đã vượt quá số lần thử cho phép. Vui lòng yêu cầu mã mới.",
                    400);
            }

            var remaining = MaxOtpAttempts - otpRecord.AttemptCount;
            throw new DomainException(
                "OTP_INVALID",
                $"Mã OTP không chính xác. Bạn còn {remaining} lần thử.",
                400);
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword, workFactor: BcryptWorkFactor);
        user.UpdatedAt = nowUtc;
        otpRecord.UsedAt = nowUtc;

        var activeTokens = await dbContext.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = nowUtc;
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: user.Id,
            actorRole: user.Role.ToString(),
            action: "AUTH_PASSWORD_RESET",
            entity: "User",
            entityId: user.Id.ToString(),
            metadata: new
            {
                revokedRefreshTokenCount = activeTokens.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return new MessageResponse("Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại.");
    }

    public async Task<UserInfoDto> GetMeAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        if (user is null)
        {
            throw new DomainException("USER_NOT_FOUND", "Không tìm thấy thông tin người dùng.", 404);
        }

        return MapUserInfo(user);
    }

    private (RefreshToken Entity, string RawToken) CreateRefreshTokenEntity(
        Guid userId,
        Guid familyId,
        DateTimeOffset nowUtc)
    {
        var rawToken = jwtTokenService.GenerateRefreshToken();
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = jwtTokenService.HashToken(rawToken),
            FamilyId = familyId,
            ExpiresAt = nowUtc.AddDays(RefreshTokenDays),
            CreatedAt = nowUtc
        };
        return (entity, rawToken);
    }

    private AuthResponse BuildAuthResponse(
        User user,
        string rawRefreshToken,
        DateTimeOffset refreshTokenExpiresAt)
    {
        var accessToken = jwtTokenService.CreateAccessToken(
            userId: user.Id,
            role: user.Role.ToString(),
            email: user.Email,
            phone: user.Phone,
            fullName: user.FullName);

        return new AuthResponse(
            AccessToken: accessToken,
            RefreshToken: rawRefreshToken,
            RefreshTokenExpiresAt: refreshTokenExpiresAt,
            User: MapUserInfo(user));
    }

    private async Task<User?> FindUserByIdentifierAsync(string identifier, CancellationToken ct)
    {
        var trimmed = identifier.Trim();
        if (trimmed.Contains('@', StringComparison.Ordinal))
        {
            var normalizedEmail = NormalizeEmail(trimmed);
            return await dbContext.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        }

        var normalizedPhone = NormalizePhone(trimmed);
        return await dbContext.Users.FirstOrDefaultAsync(u => u.Phone == normalizedPhone, ct);
    }

    private static UserInfoDto MapUserInfo(User user) => new(
        Id: user.Id,
        FullName: user.FullName,
        Email: user.Email,
        Phone: user.Phone,
        Role: user.Role.ToString(),
        IsLocked: user.IsLocked,
        LockedReason: user.LockedReason,
        LockedAt: user.LockedAt,
        CreatedAt: user.CreatedAt);

    private static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        return email.Trim().ToLowerInvariant();
    }

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var stripped = new string(phone.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return string.IsNullOrWhiteSpace(stripped) ? null : stripped;
    }

    private static bool IsValidEmailFormat(string email)
    {
        if (email.Length > 256 || email.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var atIndex = email.IndexOf('@');
        if (atIndex <= 0 || atIndex != email.LastIndexOf('@'))
        {
            return false;
        }

        var domain = email[(atIndex + 1)..];
        var dotIndex = domain.IndexOf('.');
        return dotIndex > 0 && dotIndex < domain.Length - 1;
    }

    private async Task<(bool IsLockedOrInactive, string Message)> CheckUserLockedOrInactiveAsync(
        User user,
        CancellationToken ct)
    {
        if (user.IsLocked)
        {
            return (true, BuildLockedMessage(user.LockedReason));
        }

        if (user.Role == UserRole.Staff &&
            await dbContext.StaffProfiles.AsNoTracking().AnyAsync(s => s.UserId == user.Id && !s.IsActive, ct))
        {
            return (true, "Tài khoản nhân viên đã tạm ngưng hoạt động. Vui lòng liên hệ quản trị viên.");
        }

        if (user.Role == UserRole.PT &&
            await dbContext.PtProfiles.AsNoTracking().AnyAsync(p => p.UserId == user.Id && !p.IsActive, ct))
        {
            return (true, "Tài khoản huấn luyện viên đã tạm ngưng hoạt động. Vui lòng liên hệ quản trị viên.");
        }

        return (false, string.Empty);
    }

    private static string BuildLockedMessage(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return "Tài khoản của bạn đã bị khóa. Vui lòng liên hệ quầy lễ tân hoặc quản trị viên.";
        }

        return $"Tài khoản của bạn đã bị khóa. Lý do: {reason}. Vui lòng liên hệ quầy lễ tân hoặc quản trị viên.";
    }
}

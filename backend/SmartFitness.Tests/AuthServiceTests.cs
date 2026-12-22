using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class AuthServiceTests
{
    private sealed class CapturingEmailSender : IEmailSender
    {
        public string? LastTo { get; private set; }
        public string? LastSubject { get; private set; }
        public string? LastBody { get; private set; }

        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            LastTo = to;
            LastSubject = subject;
            LastBody = body;
            return Task.CompletedTask;
        }

        public string ExtractOtp()
        {
            Assert.NotNull(LastBody);
            var match = Regex.Match(LastBody!, @"\b(\d{6})\b");
            Assert.True(match.Success, $"Không tìm thấy OTP 6 chữ số trong nội dung email: {LastBody}");
            return match.Groups[1].Value;
        }
    }

    private static (
        SmartFitnessDbContext Db,
        AuthService Service,
        JwtTokenService Jwt,
        CapturingEmailSender Email,
        UserLockCache LockCache) CreateSut()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"smart-fitness-auth-{Guid.NewGuid()}")
            .Options;

        var db = new SmartFitnessDbContext(options);
        var jwt = new JwtTokenService(new JwtOptions
        {
            Issuer = "SmartFitness.Api",
            Audience = "SmartFitness.Client",
            SecretKey = "test-secret-key-with-at-least-32-bytes-length!",
            AccessTokenMinutes = 15
        });
        var email = new CapturingEmailSender();
        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var lockCache = new UserLockCache(db, memoryCache, NullLogger<UserLockCache>.Instance, redis: null);
        var eventLogService = new EventLogService(db);
        var authService = new AuthService(db, jwt, eventLogService, email, lockCache);
        return (db, authService, jwt, email, lockCache);
    }

    [Fact]
    public async Task RegisterWithEmail_SucceedsReturnsTokensAndLogsWithoutSecrets()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;
        const string password = "StrongPassword#123";

        var result = await service.RegisterAsync(
            new RegisterRequest("Member@Example.COM", null, password, "Nguyễn Văn An"),
            "127.0.0.1");

        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.RefreshToken));
        Assert.Equal("member@example.com", result.User.Email);
        Assert.Equal("Member", result.User.Role);
        Assert.Equal("Nguyễn Văn An", result.User.FullName);

        var log = await db.EventLogs.SingleAsync(l => l.Action == "AUTH_REGISTER");
        Assert.DoesNotContain(password, log.MetadataJson);
        Assert.DoesNotContain(result.AccessToken, log.MetadataJson);
        Assert.DoesNotContain(result.RefreshToken, log.MetadataJson);
    }

    [Fact]
    public async Task RegisterMissingBothEmailAndPhone_Throws400()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.RegisterAsync(
                new RegisterRequest("   ", "", "StrongPassword#123", "Nguyễn Văn An"),
                "127.0.0.1"));

        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task RegisterDuplicateEmail_Throws409MentioningEmail()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;

        await service.RegisterAsync(
            new RegisterRequest("dup@example.com", null, "StrongPassword#123", "Người Dùng 1"),
            "127.0.0.1");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.RegisterAsync(
                new RegisterRequest("DUP@example.com", null, "AnotherPass#123", "Người Dùng 2"),
                "127.0.0.1"));

        Assert.Equal(409, ex.StatusCode);
        Assert.Contains("Email", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RegisterDuplicatePhone_Throws409MentioningPhone()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;

        await service.RegisterAsync(
            new RegisterRequest(null, "0901 234 567", "StrongPassword#123", "Người Dùng 1"),
            "127.0.0.1");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.RegisterAsync(
                new RegisterRequest(null, "0901234567", "AnotherPass#123", "Người Dùng 2"),
                "127.0.0.1"));

        Assert.Equal(409, ex.StatusCode);
        Assert.Contains("Số điện thoại", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoginWithEmailOrPhone_SucceedsAndWrongPasswordThrows401()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;

        await service.RegisterAsync(
            new RegisterRequest("user@smartfitness.vn", "0987 654 321", "MySecretPass1", "Trần Thị Bình"),
            "127.0.0.1");

        var byEmail = await service.LoginAsync(
            new LoginRequest("USER@smartfitness.vn", "MySecretPass1"),
            "127.0.0.1");
        Assert.False(string.IsNullOrWhiteSpace(byEmail.AccessToken));

        var byPhone = await service.LoginAsync(
            new LoginRequest("0987 654 321", "MySecretPass1"),
            "127.0.0.1");
        Assert.False(string.IsNullOrWhiteSpace(byPhone.AccessToken));

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.LoginAsync(new LoginRequest("user@smartfitness.vn", "WrongPass999"), "127.0.0.1"));
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task RefreshRotatesToken_AndReusingRevokedTokenRevokesEntireFamily()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;

        var registered = await service.RegisterAsync(
            new RegisterRequest("rotate@example.com", null, "StrongPass#1", "Lê Văn Cường"),
            "127.0.0.1");

        var rotated = await service.RefreshAsync(
            new RefreshTokenRequest(registered.RefreshToken),
            "127.0.0.1");

        Assert.NotEqual(registered.RefreshToken, rotated.RefreshToken);

        // Reuse the old revoked refresh token
        var reuseEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.RefreshAsync(new RefreshTokenRequest(registered.RefreshToken), "127.0.0.1"));
        Assert.Equal(401, reuseEx.StatusCode);

        // The newer token in the same family must now be revoked too
        var allRevoked = await db.RefreshTokens.AllAsync(t => t.RevokedAt != null);
        Assert.True(allRevoked);

        var rotatedRetryEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.RefreshAsync(new RefreshTokenRequest(rotated.RefreshToken), "127.0.0.1"));
        Assert.Equal(401, rotatedRetryEx.StatusCode);
    }

    [Fact]
    public async Task ForgotAndResetPassword_ChangesPasswordRevokesTokensAndRedactsLogs()
    {
        var (db, service, _, email, _) = CreateSut();
        await using var _ = db;
        const string oldPassword = "OldPassword#123";
        const string newPassword = "NewPassword#456";

        var registered = await service.RegisterAsync(
            new RegisterRequest("reset@example.com", null, oldPassword, "Phạm Minh Đức"),
            "127.0.0.1");

        await service.ForgotPasswordAsync(new ForgotPasswordRequest("reset@example.com"), "127.0.0.1");
        var otp = email.ExtractOtp();

        await service.ResetPasswordAsync(
            new ResetPasswordRequest("reset@example.com", otp, newPassword),
            "127.0.0.1");

        // Old refresh token is revoked
        var refreshEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.RefreshAsync(new RefreshTokenRequest(registered.RefreshToken), "127.0.0.1"));
        Assert.Equal(401, refreshEx.StatusCode);

        // Old password fails, new password succeeds
        await Assert.ThrowsAsync<DomainException>(() =>
            service.LoginAsync(new LoginRequest("reset@example.com", oldPassword), "127.0.0.1"));

        var loginNew = await service.LoginAsync(
            new LoginRequest("reset@example.com", newPassword),
            "127.0.0.1");
        Assert.False(string.IsNullOrWhiteSpace(loginNew.AccessToken));

        // Ensure event logs never store OTP or passwords
        var logs = await db.EventLogs.ToListAsync();
        foreach (var log in logs)
        {
            Assert.DoesNotContain(otp, log.MetadataJson);
            Assert.DoesNotContain(oldPassword, log.MetadataJson);
            Assert.DoesNotContain(newPassword, log.MetadataJson);
        }
    }

    [Fact]
    public async Task ResetPasswordWithWrongOtpFiveTimes_LocksOtpOnSubsequentAttempts()
    {
        var (db, service, _, email, _) = CreateSut();
        await using var _ = db;

        await service.RegisterAsync(
            new RegisterRequest("bruteforce@example.com", null, "StrongPass#123", "Đỗ Gia Huy"),
            "127.0.0.1");

        await service.ForgotPasswordAsync(new ForgotPasswordRequest("bruteforce@example.com"), "127.0.0.1");
        var validOtp = email.ExtractOtp();
        var wrongOtp = validOtp == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++)
        {
            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                service.ResetPasswordAsync(
                    new ResetPasswordRequest("bruteforce@example.com", wrongOtp, "NewStrong#999"),
                    "127.0.0.1"));
            Assert.Equal(400, ex.StatusCode);
        }

        // Even the real OTP must now be rejected because AttemptCount == 5
        var lockedEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ResetPasswordAsync(
                new ResetPasswordRequest("bruteforce@example.com", validOtp, "NewStrong#999"),
                "127.0.0.1"));
        Assert.Equal(400, lockedEx.StatusCode);
        Assert.Equal("OTP_ATTEMPTS_EXCEEDED", lockedEx.Code);
    }

    [Fact]
    public async Task ResetPasswordWithExpiredOtp_Throws400()
    {
        var (db, service, _, email, _) = CreateSut();
        await using var _ = db;

        await service.RegisterAsync(
            new RegisterRequest("expired@example.com", null, "StrongPass#123", "Vũ Thảo Linh"),
            "127.0.0.1");

        await service.ForgotPasswordAsync(new ForgotPasswordRequest("expired@example.com"), "127.0.0.1");
        var otp = email.ExtractOtp();

        var record = await db.PasswordResetOtps.SingleAsync();
        record.ExpiresAt = VietnamTime.NowUtc.AddMinutes(-1);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.ResetPasswordAsync(
                new ResetPasswordRequest("expired@example.com", otp, "NewStrong#999"),
                "127.0.0.1"));
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        var (db, service, _, _, _) = CreateSut();
        await using var _ = db;

        var registered = await service.RegisterAsync(
            new RegisterRequest("logout@example.com", null, "StrongPass#123", "Hoàng Nam"),
            "127.0.0.1");

        await service.LogoutAsync(
            new LogoutRequest(registered.RefreshToken),
            registered.User.Id,
            registered.User.Role,
            "127.0.0.1");

        var stored = await db.RefreshTokens.SingleAsync();
        Assert.NotNull(stored.RevokedAt);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.RefreshAsync(new RefreshTokenRequest(registered.RefreshToken), "127.0.0.1"));
        Assert.Equal(401, ex.StatusCode);
    }
}

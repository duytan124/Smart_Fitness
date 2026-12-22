using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class MemberLockTests
{
    private sealed class RecordingLockHook : IMemberLockHook
    {
        public List<(Guid MemberId, string Reason)> Calls { get; } = [];

        public Task OnMemberLockedAsync(Guid memberId, string reason, CancellationToken ct = default)
        {
            Calls.Add((memberId, reason));
            return Task.CompletedTask;
        }
    }

    private sealed class NoopEmailSender : IEmailSender
    {
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private static (
        SmartFitnessDbContext Db,
        AuthService Auth,
        MemberAccountService Members,
        UserLockCache LockCache,
        RecordingLockHook Hook) CreateSut()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"smart-fitness-lock-{Guid.NewGuid()}")
            .Options;

        var db = new SmartFitnessDbContext(options);
        var jwt = new JwtTokenService(new JwtOptions
        {
            Issuer = "SmartFitness.Api",
            Audience = "SmartFitness.Client",
            SecretKey = "test-secret-key-with-at-least-32-bytes-length!",
            AccessTokenMinutes = 15
        });
        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var lockCache = new UserLockCache(db, memoryCache, NullLogger<UserLockCache>.Instance, redis: null);
        var eventLogService = new EventLogService(db);
        var hook = new RecordingLockHook();
        var auth = new AuthService(db, jwt, eventLogService, new NoopEmailSender(), lockCache);
        var members = new MemberAccountService(db, lockCache, eventLogService, [hook]);
        return (db, auth, members, lockCache, hook);
    }

    [Fact]
    public async Task LockMember_BlocksLoginAndActiveJwt_InvokesHook_AndUnlockRestoresLogin()
    {
        var (db, auth, members, lockCache, hook) = CreateSut();
        await using var _ = db;
        var adminId = Guid.NewGuid();

        var registered = await auth.RegisterAsync(
            new RegisterRequest("member-lock@example.com", "0911222333", "StrongPass#123", "Nguyễn Thị Hoa"),
            "127.0.0.1");

        // Lock member
        const string reason = "Vi phạm nội quy phòng tập";
        var locked = await members.LockAsync(registered.User.Id, reason, adminId, "10.0.0.1");
        Assert.True(locked.IsLocked);
        Assert.Equal(reason, locked.LockedReason);
        Assert.NotNull(locked.LockedAt);

        // Hook called once with exact memberId & reason
        var hookCall = Assert.Single(hook.Calls);
        Assert.Equal(registered.User.Id, hookCall.MemberId);
        Assert.Equal(reason, hookCall.Reason);

        // Login blocked with 403
        var loginEx = await Assert.ThrowsAsync<DomainException>(() =>
            auth.LoginAsync(new LoginRequest("member-lock@example.com", "StrongPass#123"), "127.0.0.1"));
        Assert.Equal(403, loginEx.StatusCode);
        Assert.Contains(reason, loginEx.Message);

        // Active JWT blocked by AccountLockEnforcementMiddleware with 403 ACCOUNT_LOCKED
        var nextCalled = false;
        var middleware = new AccountLockEnforcementMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, registered.User.Id.ToString()),
                new Claim(ClaimTypes.Role, nameof(UserRole.Member))
            ], authenticationType: "Bearer")),
            Response = { Body = new MemoryStream() }
        };

        await middleware.InvokeAsync(httpContext, lockCache);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, httpContext.Response.StatusCode);
        httpContext.Response.Body.Seek(0, SeekOrigin.Begin);
        using var doc = await JsonDocument.ParseAsync(httpContext.Response.Body);
        Assert.Equal("ACCOUNT_LOCKED", doc.RootElement.GetProperty("code").GetString());

        // Unlock restores login and middleware access
        var unlocked = await members.UnlockAsync(registered.User.Id, adminId, "10.0.0.1");
        Assert.False(unlocked.IsLocked);
        Assert.Null(unlocked.LockedReason);

        var relogin = await auth.LoginAsync(
            new LoginRequest("member-lock@example.com", "StrongPass#123"),
            "127.0.0.1");
        Assert.False(string.IsNullOrWhiteSpace(relogin.AccessToken));

        var unlockedHttpContext = new DefaultHttpContext
        {
            User = httpContext.User,
            Response = { Body = new MemoryStream() }
        };
        await middleware.InvokeAsync(unlockedHttpContext, lockCache);
        Assert.True(nextCalled);
    }

    [Fact]
    public async Task LockMemberWithEmptyReason_Throws400()
    {
        var (db, auth, members, _, hook) = CreateSut();
        await using var _ = db;

        var registered = await auth.RegisterAsync(
            new RegisterRequest("empty-reason@example.com", null, "StrongPass#123", "Bùi Anh Tuấn"),
            "127.0.0.1");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            members.LockAsync(registered.User.Id, "   ", Guid.NewGuid(), "127.0.0.1"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Empty(hook.Calls);
    }
}

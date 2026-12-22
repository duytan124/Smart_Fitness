using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class CheckinServiceTests
{
    private const string TestSecretKey = "test-qr-checkin-hmac-secret-key-at-least-32-bytes!";

    private sealed record TestHarness(
        SmartFitnessDbContext Db,
        RedisCheckinTokenStore TokenStore,
        CheckinService Service,
        QrCheckinOptions Options,
        User Staff,
        User Member);

    private static async Task<TestHarness> CreateHarnessAsync(
        SubscriptionRecordStatus? hvStatus = SubscriptionRecordStatus.Active,
        int endDaysOffset = 30,
        bool memberLocked = false)
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"checkin_tests_{Guid.NewGuid():N}")
            .Options;

        var db = new SmartFitnessDbContext(dbOptions);
        var nowUtc = VietnamTime.NowUtc;

        var staff = new User
        {
            Id = Guid.NewGuid(),
            Email = "letan@test.local",
            FullName = "Lễ Tân Kiểm Thử",
            PasswordHash = "hash",
            Role = UserRole.Staff,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "hoivien.pii@example.com",
            Phone = "0901234567",
            FullName = "Nguyễn Văn Hội Viên",
            PasswordHash = "hash",
            Role = UserRole.Member,
            IsLocked = memberLocked,
            LockedReason = memberLocked ? "Vi phạm nội quy" : null,
            LockedAt = memberLocked ? nowUtc : null,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(staff, member);

        if (hvStatus.HasValue)
        {
            var plan = new MembershipPlan
            {
                Id = Guid.NewGuid(),
                Name = "Gói 1 tháng",
                DurationDays = 30,
                DurationMonths = 1,
                PriceVnd = 500_000m,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            db.MembershipPlans.Add(plan);

            var sub = new Subscription
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Kind = SubscriptionKind.Hv,
                MembershipPlanId = plan.Id,
                Status = hvStatus.Value,
                StartAt = nowUtc.AddDays(-5),
                EndAt = nowUtc.AddDays(endDaysOffset),
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            };
            db.Subscriptions.Add(sub);
        }

        await db.SaveChangesAsync();

        var gateService = new DatabaseSubscriptionGateService(db);
        var tokenStore = new RedisCheckinTokenStore(NullLogger<RedisCheckinTokenStore>.Instance, redis: null);
        var eventLogService = new EventLogService(db);
        var options = new QrCheckinOptions
        {
            SecretKey = TestSecretKey,
            TtlSeconds = DynamicQrSigner.DefaultTtlSeconds
        };

        var service = new CheckinService(db, gateService, tokenStore, eventLogService, options);
        return new TestHarness(db, tokenStore, service, options, staff, member);
    }

    [Fact]
    public async Task ValidQr_AllowsCheckin_MarksFirstToday_AndPersistsLog()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr = await h.Service.GenerateMemberQrAsync(h.Member.Id);
        Assert.Equal(45, qr.TtlSeconds);
        Assert.Equal(DynamicQrSigner.ShortCodeLength, qr.ShortCode.Length);

        var result = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, qr.Token, ipAddress: "127.0.0.1");

        Assert.True(result.Allowed);
        Assert.Equal(nameof(CheckinStatus.Success), result.Status);
        Assert.Equal("CHECKIN_SUCCESS", result.Code);
        Assert.True(result.IsFirstCheckinToday);
        Assert.Equal(h.Member.Id, result.MemberId);
        Assert.Equal(h.Member.FullName, result.MemberName);
        Assert.NotNull(result.MembershipEndAt);

        var logs = await h.Db.CheckinLogs.ToListAsync();
        Assert.Single(logs);
        Assert.Equal(CheckinStatus.Success, logs[0].Status);
        Assert.Equal(CheckinMethod.Qr, logs[0].Method);
        Assert.True(logs[0].IsFirstCheckinToday);
        Assert.Equal(h.Staff.Id, logs[0].StaffId);

        var eventLogs = await h.Db.EventLogs.ToListAsync();
        Assert.Single(eventLogs);
        Assert.DoesNotContain(qr.Token, eventLogs[0].MetadataJson, StringComparison.Ordinal);
        Assert.DoesNotContain(qr.ShortCode, eventLogs[0].MetadataJson, StringComparison.Ordinal);
        Assert.DoesNotContain(h.Member.Email!, eventLogs[0].MetadataJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SecondScanOfSameQr_IsRejectedWithTokenUsedOrExpired_AndPersistsRejectedLog()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr = await h.Service.GenerateMemberQrAsync(h.Member.Id);

        var first = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, qr.Token);
        var second = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, qr.Token);

        Assert.True(first.Allowed);
        Assert.False(second.Allowed);
        Assert.Equal(nameof(CheckinStatus.Rejected), second.Status);
        Assert.Equal("TOKEN_USED_OR_EXPIRED", second.Code);
        Assert.False(second.IsFirstCheckinToday);

        var logs = await h.Db.CheckinLogs.OrderBy(l => l.CheckedInAt).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.Equal(CheckinStatus.Success, logs[0].Status);
        Assert.Equal(CheckinStatus.Rejected, logs[1].Status);
        Assert.Equal("TOKEN_USED_OR_EXPIRED", logs[1].RejectReason);
    }

    [Fact]
    public async Task ConsumingByShortCode_InvalidatesFullSignedToken()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr = await h.Service.GenerateMemberQrAsync(h.Member.Id);

        // Kiểm tra chuẩn hóa chữ thường và khoảng trắng / dấu gạch ngang.
        var typedCode = $"{qr.ShortCode[..4].ToLowerInvariant()}-{qr.ShortCode[4..].ToLowerInvariant()}";
        var byShortCode = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, typedCode);
        var byFullToken = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, qr.Token);

        Assert.True(byShortCode.Allowed);
        Assert.Equal(h.Member.Id, byShortCode.MemberId);
        Assert.True(byShortCode.IsFirstCheckinToday);

        Assert.False(byFullToken.Allowed);
        Assert.Equal(nameof(CheckinStatus.Rejected), byFullToken.Status);
        Assert.Equal("TOKEN_USED_OR_EXPIRED", byFullToken.Code);
    }

    [Fact]
    public async Task ConcurrentScanOfQrAndShortCode_AllowsExactlyOne()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr = await h.Service.GenerateMemberQrAsync(h.Member.Id);
        var parsed = DynamicQrSigner.VerifyToken(qr.Token, TestSecretKey, VietnamTime.NowUtc);
        Assert.Equal(QrTokenValidationStatus.Valid, parsed.Status);

        var results = await Task.WhenAll(
            h.TokenStore.ConsumeByJtiAsync(parsed.Jti!),
            h.TokenStore.ConsumeByShortCodeAsync(qr.ShortCode));

        var succeededCount = results.Count(r => r.HasValue);
        Assert.Equal(1, succeededCount);
    }

    [Fact]
    public async Task TamperedQrSignature_IsRejectedWithTokenInvalid_AndWritesNoFakeMemberLog()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr = await h.Service.GenerateMemberQrAsync(h.Member.Id);
        var parts = qr.Token.Split('.');
        var tamperedSig = parts[1][0] == 'A' ? $"B{parts[1][1..]}" : $"A{parts[1][1..]}";
        var tamperedToken = $"{parts[0]}.{tamperedSig}";

        var result = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, tamperedToken);

        Assert.False(result.Allowed);
        Assert.Equal(nameof(CheckinStatus.Rejected), result.Status);
        Assert.Equal("TOKEN_INVALID", result.Code);
        Assert.Null(result.MemberId);

        Assert.Empty(await h.Db.CheckinLogs.ToListAsync());

        var eventLogs = await h.Db.EventLogs.ToListAsync();
        Assert.Single(eventLogs);
        Assert.Equal("CHECKIN_REJECTED", eventLogs[0].Action);
        Assert.DoesNotContain(tamperedToken, eventLogs[0].MetadataJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExpiredQr_IsRejectedWithTokenExpired()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var pastTime = VietnamTime.NowUtc.AddSeconds(-120);
        var expired = DynamicQrSigner.SignToken(h.Member.Id, h.Options.SecretKey, pastTime, 45);
        await h.TokenStore.StoreAsync(expired.Jti, "ABCD2345", h.Member.Id, TimeSpan.FromSeconds(45));

        var result = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, expired.Token);

        Assert.False(result.Allowed);
        Assert.Equal(nameof(CheckinStatus.Rejected), result.Status);
        Assert.Equal("TOKEN_EXPIRED", result.Code);
        Assert.Equal(h.Member.Id, result.MemberId);

        var logs = await h.Db.CheckinLogs.ToListAsync();
        Assert.Single(logs);
        Assert.Equal(CheckinStatus.Rejected, logs[0].Status);
        Assert.Equal("TOKEN_EXPIRED", logs[0].RejectReason);
    }

    [Theory]
    [InlineData(SubscriptionRecordStatus.Frozen, 30)]
    [InlineData(SubscriptionRecordStatus.Active, -1)]
    public async Task FrozenOrExpiredMembership_BlocksGenerateAndVerify(
        SubscriptionRecordStatus status,
        int endDaysOffset)
    {
        var h = await CreateHarnessAsync(hvStatus: status, endDaysOffset: endDaysOffset);
        await using var _ = h.Db;

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Service.GenerateMemberQrAsync(h.Member.Id));
        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("MEMBERSHIP_INACTIVE", ex.Code);

        // Mô phỏng trường hợp token được phát trước khi gói chuyển sang bảo lưu/hết hạn.
        var signed = DynamicQrSigner.SignToken(h.Member.Id, h.Options.SecretKey, VietnamTime.NowUtc, 45);
        await h.TokenStore.StoreAsync(signed.Jti, "WXYZ2345", h.Member.Id, TimeSpan.FromSeconds(45));

        var verify = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, signed.Token);
        Assert.False(verify.Allowed);
        Assert.Equal(nameof(CheckinStatus.Rejected), verify.Status);
        Assert.Equal("MEMBERSHIP_INACTIVE", verify.Code);
        Assert.Equal(h.Member.Id, verify.MemberId);
    }

    [Fact]
    public async Task TwoDistinctQrsOnSameVietnamDate_BothAllowed_OnlyFirstCountsForStreak()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr1 = await h.Service.GenerateMemberQrAsync(h.Member.Id);
        var qr2 = await h.Service.GenerateMemberQrAsync(h.Member.Id);

        var first = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, qr1.Token);
        var second = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, qr2.Token);

        Assert.True(first.Allowed);
        Assert.True(first.IsFirstCheckinToday);

        Assert.True(second.Allowed);
        Assert.False(second.IsFirstCheckinToday);

        var logs = await h.Db.CheckinLogs.OrderBy(l => l.CheckedInAt).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.Equal(logs[0].VietnamDate, logs[1].VietnamDate);
        Assert.True(logs[0].IsFirstCheckinToday);
        Assert.False(logs[1].IsFirstCheckinToday);
    }

    [Fact]
    public async Task LockedMember_IsRejectedWithAccountLocked()
    {
        var h = await CreateHarnessAsync(hvStatus: SubscriptionRecordStatus.Active, endDaysOffset: 30, memberLocked: true);
        await using var _ = h.Db;

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Service.GenerateMemberQrAsync(h.Member.Id));
        Assert.Equal(403, ex.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", ex.Code);

        var signed = DynamicQrSigner.SignToken(h.Member.Id, h.Options.SecretKey, VietnamTime.NowUtc, 45);
        await h.TokenStore.StoreAsync(signed.Jti, "LOCK2345", h.Member.Id, TimeSpan.FromSeconds(45));

        var verify = await h.Service.VerifyQrCheckinAsync(h.Staff.Id, signed.Token);
        Assert.False(verify.Allowed);
        Assert.Equal(nameof(CheckinStatus.Rejected), verify.Status);
        Assert.Equal("ACCOUNT_LOCKED", verify.Code);
        Assert.Equal(h.Member.Id, verify.MemberId);
    }

    [Fact]
    public async Task QrPayload_ContainsOnlyJtiUidExp_AndNoPii()
    {
        var h = await CreateHarnessAsync();
        await using var _ = h.Db;

        var qr = await h.Service.GenerateMemberQrAsync(h.Member.Id);
        var parts = qr.Token.Split('.');
        Assert.Equal(2, parts.Length);

        var decoded = DynamicQrSigner.TryBase64UrlDecode(parts[0], out var payloadBytes);
        Assert.True(decoded);

        var json = Encoding.UTF8.GetString(payloadBytes);
        using var doc = JsonDocument.Parse(json);
        var propertyNames = doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToList();

        Assert.Equal(["exp", "jti", "uid"], propertyNames);
        Assert.DoesNotContain(h.Member.Email!, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(h.Member.Phone!, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(h.Member.FullName, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phone", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("name", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DynamicQrSigner_ClampsTtlWithin30To60Seconds()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_766_000_000);
        var low = DynamicQrSigner.SignToken(Guid.NewGuid(), TestSecretKey, now, ttlSeconds: 5);
        var high = DynamicQrSigner.SignToken(Guid.NewGuid(), TestSecretKey, now, ttlSeconds: 180);

        Assert.Equal(30, low.TtlSeconds);
        Assert.Equal(now.AddSeconds(30), low.ExpiresAt);

        Assert.Equal(60, high.TtlSeconds);
        Assert.Equal(now.AddSeconds(60), high.ExpiresAt);
    }
}

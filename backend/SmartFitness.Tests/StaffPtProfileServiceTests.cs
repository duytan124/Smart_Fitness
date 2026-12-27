using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class StaffPtProfileServiceTests
{
    private static (
        SmartFitnessDbContext Db,
        StaffPtService StaffPtService,
        MemberProfileService MemberProfileService,
        Guid AdminId) CreateSut()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"smart-fitness-m1-profiles-{Guid.NewGuid()}")
            .Options;

        var db = new SmartFitnessDbContext(options);
        var eventLogService = new EventLogService(db);
        var staffPtService = new StaffPtService(db, eventLogService);
        var memberProfileService = new MemberProfileService(db, eventLogService);

        var adminId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = adminId,
            FullName = "Quản trị viên",
            Email = "admin@smartfitness.vn",
            PasswordHash = "hash",
            Role = UserRole.Admin,
            CreatedAt = VietnamTime.NowUtc,
            UpdatedAt = VietnamTime.NowUtc
        });
        db.SaveChanges();

        return (db, staffPtService, memberProfileService, adminId);
    }

    private static async Task<User> SeedMemberAsync(SmartFitnessDbContext db, string email = "member@smartfitness.vn")
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Nguyễn Hội Viên",
            Email = email,
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = VietnamTime.NowUtc,
            UpdatedAt = VietnamTime.NowUtc
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task CreateStaff_GeneratesCodeLogsEventWithoutPasswordAndRejectsDuplicateEmail()
    {
        var (db, staffPtService, _, adminId) = CreateSut();
        await using var _ = db;
        const string password = "SecretStaffPassword#123";

        var created = await staffPtService.CreateStaffAsync(
            new CreateStaffRequest("Trần Lễ Tân", "letan@smartfitness.vn", "0901234567", password, null, null),
            adminId,
            "127.0.0.1");

        Assert.StartsWith("NV-", created.EmployeeCode);
        Assert.True(created.IsActive);

        var log = await db.EventLogs.SingleAsync(l => l.Action == "STAFF_CREATED");
        Assert.DoesNotContain(password, log.MetadataJson);

        var dupEx = await Assert.ThrowsAsync<DomainException>(() =>
            staffPtService.CreateStaffAsync(
                new CreateStaffRequest("Lễ Tân 2", "LETAN@smartfitness.vn", "0907654321", password, null, null),
                adminId,
                "127.0.0.1"));

        Assert.Equal(409, dupEx.StatusCode);
    }

    [Theory]
    [InlineData("Junior", 5)]
    [InlineData("Senior", 8)]
    [InlineData("Master", 10)]
    public async Task CreatePt_UsesDefaultCommissionForTierWhenOmitted(string tier, decimal expectedPercent)
    {
        var (db, staffPtService, _, adminId) = CreateSut();
        await using var _ = db;
        const string password = "SecretPtPassword#123";

        var created = await staffPtService.CreatePtAsync(
            new CreatePtRequest(
                $"PT {tier}",
                $"{tier.ToLowerInvariant()}@smartfitness.vn",
                null,
                password,
                tier,
                8_000_000m,
                250_000m,
                null,
                "Chuyên gia thể hình"),
            adminId,
            "127.0.0.1");

        Assert.Equal(tier, created.Tier);
        Assert.Equal(expectedPercent, created.CommissionPercent);

        var log = await db.EventLogs.SingleAsync(l => l.Action == "PT_CREATED");
        Assert.DoesNotContain(password, log.MetadataJson);
    }

    [Fact]
    public async Task CreatePt_CommissionAbove30Percent_Throws400()
    {
        var (db, staffPtService, _, adminId) = CreateSut();
        await using var _ = db;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            staffPtService.CreatePtAsync(
                new CreatePtRequest(
                    "PT Quá Trần",
                    "ptmax@smartfitness.vn",
                    null,
                    "StrongPass#123",
                    "Senior",
                    10_000_000m,
                    300_000m,
                    30.01m,
                    null),
                adminId,
                "127.0.0.1"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_COMMISSION_PERCENT", ex.Code);
    }

    [Fact]
    public async Task ListPublicPts_ExcludesInactivePtsAndExposesOnlyPublicFields()
    {
        var (db, staffPtService, _, adminId) = CreateSut();
        await using var _ = db;

        var pt1 = await staffPtService.CreatePtAsync(
            new CreatePtRequest("PT Hoạt Động", "pt1@smartfitness.vn", null, "StrongPass#123", "Master", 12_000_000m, 400_000m, 12m, "Bio 1"),
            adminId,
            "127.0.0.1");

        var pt2 = await staffPtService.CreatePtAsync(
            new CreatePtRequest("PT Tạm Ngưng", "pt2@smartfitness.vn", null, "StrongPass#123", "Junior", 7_000_000m, 200_000m, 5m, "Bio 2"),
            adminId,
            "127.0.0.1");

        await staffPtService.UpdatePtAsync(
            pt2.UserId,
            new UpdatePtRequest(null, null, null, null, null, null, IsActive: false),
            adminId,
            "127.0.0.1");

        var publicList = await staffPtService.ListPublicPtsAsync();
        Assert.Single(publicList);
        Assert.Equal(pt1.UserId, publicList[0].Id);
        Assert.Equal("Master", publicList[0].Tier);
    }

    [Fact]
    public async Task AddBodyMeasurement_CreatesImmutableSnapshotsAndRespectsUnder18Rule()
    {
        var (db, _, memberProfileService, _) = CreateSut();
        await using var _ = db;
        var member = await SeedMemberAsync(db);

        // Hội viên 16 tuổi -> BR-06
        var under18Dob = VietnamTime.Today.AddYears(-16);
        await memberProfileService.UpdateProfileAsync(
            member.Id,
            new UpdateMemberProfileRequest(under18Dob, "Male", null, null, "Moderate", "Maintain"),
            member.Id,
            "Member",
            "127.0.0.1");

        var m1 = await memberProfileService.AddBodyMeasurementAsync(
            member.Id,
            new AddBodyMeasurementRequest(170m, 60m, VietnamTime.NowUtc.AddDays(-7)),
            member.Id,
            "Member",
            "127.0.0.1");

        var m2 = await memberProfileService.AddBodyMeasurementAsync(
            member.Id,
            new AddBodyMeasurementRequest(171m, 62m, VietnamTime.NowUtc),
            member.Id,
            "Member",
            "127.0.0.1");

        Assert.True(m1.IsUnder18);
        Assert.Null(m1.ReeKcal);
        Assert.Null(m1.TdeeKcal);
        Assert.Equal(20.8m, m1.Bmi);

        Assert.True(m2.IsUnder18);
        Assert.Null(m2.ReeKcal);
        Assert.Null(m2.TdeeKcal);
        Assert.Equal(21.2m, m2.Bmi);

        var snapshots = await memberProfileService.ListBodyMeasurementsAsync(member.Id);
        Assert.Equal(2, snapshots.Count);
        Assert.Equal(m2.Id, snapshots[0].Id);
        Assert.Equal(m1.Id, snapshots[1].Id);
        // Bản ghi cũ không bị ghi đè
        Assert.Equal(60m, snapshots[1].WeightKg);

        var profile = await memberProfileService.GetProfileAsync(member.Id);
        Assert.True(profile.IsUnder18);
        Assert.Equal(171m, profile.HeightCm);
        Assert.Equal(62m, profile.WeightKg);
        Assert.Equal(m2.Id, profile.LatestMeasurement?.Id);
    }

    [Fact]
    public async Task AddInjury_SetsAlertFlagWithoutDeletingHistoryAndRejectsInvalidCode()
    {
        var (db, _, memberProfileService, _) = CreateSut();
        await using var _ = db;
        var member = await SeedMemberAsync(db);

        var invalidEx = await Assert.ThrowsAsync<DomainException>(() =>
            memberProfileService.AddInjuryAsync(
                member.Id,
                new AddInjuryRequest("NOT_IN_CATALOG", "Severe", "Không hợp lệ"),
                member.Id,
                "Member",
                "127.0.0.1"));

        Assert.Equal(400, invalidEx.StatusCode);
        Assert.Equal("INVALID_INJURY_CODE", invalidEx.Code);

        var added = await memberProfileService.AddInjuryAsync(
            member.Id,
            new AddInjuryRequest(InjuryCatalog.KneeInjury, "Moderate", "Đau nhẹ khi Squat sâu"),
            member.Id,
            "Member",
            "127.0.0.1");

        var profileAfterAdd = await memberProfileService.GetProfileAsync(member.Id);
        Assert.True(profileAfterAdd.HasActiveInjuryAlert);
        Assert.Single(profileAfterAdd.ActiveInjuries);

        await memberProfileService.UpdateInjuryAsync(
            member.Id,
            added.Id,
            new UpdateInjuryRequest(null, "Đã hồi phục", IsActive: false),
            member.Id,
            "Member",
            "127.0.0.1");

        var profileAfterResolve = await memberProfileService.GetProfileAsync(member.Id);
        Assert.False(profileAfterResolve.HasActiveInjuryAlert);
        Assert.Empty(profileAfterResolve.ActiveInjuries);

        // Bản ghi chấn thương vẫn được lưu lịch sử (không bị xóa)
        var allInjuries = await memberProfileService.ListInjuriesAsync(member.Id);
        Assert.Single(allInjuries);
        Assert.False(allInjuries[0].IsActive);
        Assert.Equal("Đã hồi phục", allInjuries[0].Note);
    }

    private sealed class NoopEmailSender : IEmailSender
    {
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    [Fact]
    public async Task DeactivatePtAndStaff_BlocksLoginAndSetsLockCache_NormalizesPhoneAndEnforcesIdorGuard()
    {
        var (db, _, _, adminId) = CreateSut();
        await using var _ = db;
        var eventLogs = new EventLogService(db);
        var lockCache = new UserLockCache(db, new MemoryCache(new MemoryCacheOptions()), NullLogger<UserLockCache>.Instance);
        var staffPtService = new StaffPtService(db, eventLogs, lockCache);
        var jwt = new JwtTokenService(new JwtOptions
        {
            Issuer = "SmartFitness.Api",
            Audience = "SmartFitness.Client",
            SecretKey = "test-secret-key-with-at-least-32-bytes-length!",
            AccessTokenMinutes = 15
        });
        var authService = new AuthService(db, jwt, eventLogs, new NoopEmailSender(), lockCache);

        var createdPt = await staffPtService.CreatePtAsync(
            new CreatePtRequest(
                "PT Bình",
                "pt.binh@smartfitness.vn",
                "0912 345 678",
                "SecretPass#123",
                "Junior",
                5_000_000m,
                200_000m,
                null,
                null),
            adminId,
            "127.0.0.1");

        Assert.Equal("0912345678", createdPt.Phone);

        var loginOk = await authService.LoginAsync(
            new LoginRequest("0912345678", "SecretPass#123"),
            "127.0.0.1");
        Assert.False(string.IsNullOrWhiteSpace(loginOk.AccessToken));

        await staffPtService.UpdatePtAsync(
            createdPt.UserId,
            new UpdatePtRequest(null, null, null, null, null, null, IsActive: false),
            adminId,
            "127.0.0.1");

        Assert.True(await lockCache.IsUserLockedAsync(createdPt.UserId));
        var lockedEx = await Assert.ThrowsAsync<DomainException>(() =>
            authService.LoginAsync(new LoginRequest("pt.binh@smartfitness.vn", "SecretPass#123"), "127.0.0.1"));
        Assert.Equal(403, lockedEx.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", lockedEx.Code);

        // Kiểm tra IDOR Guard: PT chưa được phân công không được truy cập hội viên
        var member = await SeedMemberAsync(db, "idor-member@smartfitness.vn");
        var guard = new MemberAccessGuard(db);
        Assert.False(await guard.IsPtAssignedToMemberAsync(createdPt.UserId, member.Id));
        var idorEx = await Assert.ThrowsAsync<DomainException>(() =>
            guard.EnsurePtCanAccessMemberAsync(createdPt.UserId, member.Id));
        Assert.Equal(403, idorEx.StatusCode);
    }
}

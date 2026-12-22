using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class DatabaseSubscriptionGateServiceTests
{
    private static SmartFitnessDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"smart-fitness-m2-gate-{Guid.NewGuid()}")
            .Options;

        return new SmartFitnessDbContext(options);
    }

    private static async Task<User> SeedUserAsync(SmartFitnessDbContext db, UserRole role)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = $"Người dùng {role}",
            Email = $"{Guid.NewGuid():N}@smartfitness.vn",
            PasswordHash = "hash",
            Role = role,
            CreatedAt = VietnamTime.NowUtc,
            UpdatedAt = VietnamTime.NowUtc
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task GetMemberStatusAsync_NoHvSubscriptionsOrOnlyPt_ReturnsNone()
    {
        await using var db = CreateDb();
        var member = await SeedUserAsync(db, UserRole.Member);
        var nowUtc = VietnamTime.NowUtc;

        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-1),
            EndAt = nowUtc.AddDays(30),
            TotalSessions = 12,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        });
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var status = await gate.GetMemberStatusAsync(member.Id);

        Assert.Equal(SubscriptionStatus.None, status);
    }

    [Fact]
    public async Task GetMemberStatusAsync_ActiveHvWithFutureEnd_ReturnsActive()
    {
        await using var db = CreateDb();
        var member = await SeedUserAsync(db, UserRole.Member);
        var nowUtc = VietnamTime.NowUtc;

        db.Subscriptions.AddRange(
            new Subscription
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Kind = SubscriptionKind.Hv,
                Status = SubscriptionRecordStatus.Expired,
                StartAt = nowUtc.AddDays(-60),
                EndAt = nowUtc.AddDays(-30),
                CreatedAt = nowUtc.AddDays(-60),
                UpdatedAt = nowUtc.AddDays(-30)
            },
            new Subscription
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Kind = SubscriptionKind.Hv,
                Status = SubscriptionRecordStatus.Active,
                StartAt = nowUtc.AddDays(-1),
                EndAt = nowUtc.AddDays(29),
                CreatedAt = nowUtc.AddDays(-1),
                UpdatedAt = nowUtc.AddDays(-1)
            });
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var status = await gate.GetMemberStatusAsync(member.Id);

        Assert.Equal(SubscriptionStatus.Active, status);
    }

    [Fact]
    public async Task GetMemberStatusAsync_FrozenHvWithoutActiveFuture_ReturnsFrozen()
    {
        await using var db = CreateDb();
        var member = await SeedUserAsync(db, UserRole.Member);
        var nowUtc = VietnamTime.NowUtc;

        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Frozen,
            StartAt = nowUtc.AddDays(-15),
            EndAt = nowUtc.AddDays(15),
            FrozenAt = nowUtc.AddDays(-2),
            FreezeUsed = true,
            CreatedAt = nowUtc.AddDays(-15),
            UpdatedAt = nowUtc.AddDays(-2)
        });
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var status = await gate.GetMemberStatusAsync(member.Id);

        Assert.Equal(SubscriptionStatus.Frozen, status);
    }

    [Fact]
    public async Task GetMemberStatusAsync_ActiveStatusWithPastEndAt_ReturnsExpired()
    {
        await using var db = CreateDb();
        var member = await SeedUserAsync(db, UserRole.Member);
        var nowUtc = VietnamTime.NowUtc;

        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-31),
            EndAt = nowUtc.AddMinutes(-5),
            CreatedAt = nowUtc.AddDays(-31),
            UpdatedAt = nowUtc.AddDays(-31)
        });
        await db.SaveChangesAsync();

        var gate = new DatabaseSubscriptionGateService(db);
        var status = await gate.GetMemberStatusAsync(member.Id);

        Assert.Equal(SubscriptionStatus.Expired, status);
    }

    [Fact]
    public async Task DiscontinuePlanAndPreviewPromo_PreservesActiveSubscriptionAndDoesNotIncrementUsedCount()
    {
        await using var db = CreateDb();
        var admin = await SeedUserAsync(db, UserRole.Admin);
        var member = await SeedUserAsync(db, UserRole.Member);
        var eventLogs = new EventLogService(db);
        var planService = new PlanPromotionService(db, eventLogs);
        var gate = new DatabaseSubscriptionGateService(db);
        var queryService = new SubscriptionQueryService(db, gate);
        var nowUtc = VietnamTime.NowUtc;

        var plan = await planService.CreateMembershipPlanAsync(
            new CreateMembershipPlanRequest("Gói 3 Tháng", "Tập toàn thời gian", 90, 3, 1_500_000m),
            admin.Id,
            "127.0.0.1");

        db.Subscriptions.Add(new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = plan.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-1),
            EndAt = nowUtc.AddDays(89),
            DurationMonthsSnapshot = 3,
            CreatedAt = nowUtc.AddDays(-1),
            UpdatedAt = nowUtc.AddDays(-1)
        });
        await db.SaveChangesAsync();

        var discontinued = await planService.DiscontinueMembershipPlanAsync(plan.Id, admin.Id, "127.0.0.1");
        Assert.True(discontinued.IsDiscontinued);
        Assert.NotNull(discontinued.DiscontinuedAt);

        var publicPlans = await planService.ListMembershipPlansAsync(includeDiscontinued: false);
        Assert.Empty(publicPlans);

        var overview = await queryService.GetMemberSubscriptionsAsync(member.Id);
        Assert.Equal(nameof(SubscriptionStatus.Active), overview.CurrentGateStatus);
        Assert.Single(overview.HvSubscriptions);

        var promo = await planService.CreatePromotionAsync(
            new CreatePromotionRequest(
                "chaohe2026",
                "Ưu đãi chào hè",
                "Percent",
                10m,
                50,
                nowUtc.AddDays(-1),
                nowUtc.AddDays(10)),
            admin.Id,
            "127.0.0.1");
        Assert.Equal("CHAOHE2026", promo.Code);

        var preview = await planService.PreviewPromotionAsync(
            new PreviewPromotionRequest("  chaohe2026 ", AmountVnd: 1_500_000m));
        Assert.Equal(150_000m, preview.DiscountAmountVnd);
        Assert.Equal(1_350_000m, preview.FinalAmountVnd);

        var storedPromo = await db.Promotions.SingleAsync(p => p.Id == promo.Id);
        Assert.Equal(0, storedPromo.UsedCount);
    }
}

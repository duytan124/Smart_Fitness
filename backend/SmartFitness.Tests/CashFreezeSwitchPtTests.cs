using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class CashFreezeSwitchPtTests
{
    private sealed class RecordingFreezeHook : ISubscriptionFreezeHook
    {
        public int CallCount { get; private set; }
        public Guid? LastMemberId { get; private set; }
        public Guid? LastSubscriptionId { get; private set; }
        public DateOnly? LastFromDate { get; private set; }
        public DateOnly? LastToDate { get; private set; }
        public Exception? ExceptionToThrow { get; set; }

        public Task ValidateAndHandleBookingsOnFreezeAsync(
            Guid memberId,
            Guid subscriptionId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken ct = default)
        {
            CallCount++;
            LastMemberId = memberId;
            LastSubscriptionId = subscriptionId;
            LastFromDate = fromDate;
            LastToDate = toDate;

            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RecordingPtReassignmentHook : IPtReassignmentHook
    {
        public int CallCount { get; private set; }
        public Guid? LastSubscriptionId { get; private set; }
        public Guid? LastMemberId { get; private set; }
        public Guid? LastOldPtId { get; private set; }
        public Guid? LastNewPtId { get; private set; }

        public Task OnPtReassignedAsync(
            Guid subscriptionId,
            Guid memberId,
            Guid oldPtId,
            Guid newPtId,
            CancellationToken ct = default)
        {
            CallCount++;
            LastSubscriptionId = subscriptionId;
            LastMemberId = memberId;
            LastOldPtId = oldPtId;
            LastNewPtId = newPtId;
            return Task.CompletedTask;
        }
    }

    private static SmartFitnessDbContext CreateDbContext()
    {
        var dbOptions = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"cash_freeze_switch_{Guid.NewGuid():N}")
            .Options;

        return new SmartFitnessDbContext(dbOptions);
    }

    private static async Task<SeedData> SeedAsync(SmartFitnessDbContext db, DateTimeOffset nowUtc)
    {
        var staff1 = new User
        {
            Id = Guid.NewGuid(),
            Email = "staff1@test.local",
            FullName = "Lễ Tân An",
            PasswordHash = "hash",
            Role = UserRole.Staff,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var staff2 = new User
        {
            Id = Guid.NewGuid(),
            Email = "staff2@test.local",
            FullName = "Lễ Tân Bình",
            PasswordHash = "hash",
            Role = UserRole.Staff,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "member@test.local",
            FullName = "Hội Viên Minh",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt1 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt1@test.local",
            FullName = "HLV Một",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt2 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt2@test.local",
            FullName = "HLV Hai",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt1Profile = new PtProfile
        {
            UserId = pt1.Id,
            Tier = PtTier.Senior,
            BaseSalaryVnd = 8_000_000m,
            SessionRateVnd = 250_000m,
            CommissionPercent = 12m,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt2Profile = new PtProfile
        {
            UserId = pt2.Id,
            Tier = PtTier.Junior,
            BaseSalaryVnd = 6_000_000m,
            SessionRateVnd = 180_000m,
            CommissionPercent = 8m,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var plan1m = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = "Gói 1 tháng",
            DurationDays = 30,
            DurationMonths = 1,
            PriceVnd = 1_000_000m,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var plan3m = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = "Gói 3 tháng",
            DurationDays = 90,
            DurationMonths = 3,
            PriceVnd = 2_700_000m,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var ptPackage = new PtPackage
        {
            Id = Guid.NewGuid(),
            Name = "Gói PT 10 buổi",
            TotalSessions = 10,
            ValidityDays = 60,
            PriceVnd = 5_000_000m,
            CommissionPercentOverride = 15m,
            IsDiscontinued = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var promo = new Promotion
        {
            Id = Guid.NewGuid(),
            Code = "GIAM10",
            Name = "Giảm 10%",
            DiscountType = DiscountType.Percent,
            DiscountValue = 10m,
            MaxUses = 100,
            UsedCount = 0,
            ValidFrom = nowUtc.AddDays(-1),
            ValidTo = nowUtc.AddDays(30),
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(staff1, staff2, member, pt1, pt2);
        db.PtProfiles.AddRange(pt1Profile, pt2Profile);
        db.MembershipPlans.AddRange(plan1m, plan3m);
        db.PtPackages.Add(ptPackage);
        db.Promotions.Add(promo);
        await db.SaveChangesAsync();

        return new SeedData(staff1, staff2, member, pt1, pt2, plan1m, plan3m, ptPackage, promo);
    }

    private sealed record SeedData(
        User Staff1,
        User Staff2,
        User Member,
        User Pt1,
        User Pt2,
        MembershipPlan Plan1m,
        MembershipPlan Plan3m,
        PtPackage PtPackage,
        Promotion Promo);

    [Fact]
    public async Task RecordCashPayment_HvWithPromo_CreatesPaidInvoiceStacksSubscriptionAndIncrementsPromo()
    {
        var nowUtc = VietnamTime.NowUtc;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);
        var cashService = new CashPaymentService(db, new EventLogService(db));

        var first = await cashService.RecordCashPaymentAsync(
            seed.Staff1.Id,
            new CashPaymentRequest(
                MemberId: seed.Member.Id,
                PlanKind: "Hv",
                MembershipPlanId: seed.Plan3m.Id,
                PromotionCode: "giam10"));

        Assert.Equal("Paid", first.Invoice.Status);
        Assert.Equal("Cash", first.Invoice.PaymentMethod);
        Assert.Equal(seed.Staff1.Id, first.Invoice.StaffId);
        Assert.StartsWith("CASH-", first.Invoice.VnpTxnRef, StringComparison.Ordinal);
        Assert.Equal(2_700_000m, first.Invoice.OriginalAmountVnd);
        Assert.Equal(270_000m, first.Invoice.DiscountAmountVnd);
        Assert.Equal(2_430_000m, first.Invoice.FinalAmountVnd);
        Assert.Equal(3, first.Subscription.DurationMonthsSnapshot);
        Assert.Equal("Active", first.Subscription.Status);

        var reloadedPromo = await db.Promotions.SingleAsync(p => p.Id == seed.Promo.Id);
        Assert.Equal(1, reloadedPromo.UsedCount);

        // Renew stacked HV plan
        var second = await cashService.RecordCashPaymentAsync(
            seed.Staff2.Id,
            new CashPaymentRequest(
                MemberId: seed.Member.Id,
                PlanKind: "Hv",
                MembershipPlanId: seed.Plan1m.Id));

        Assert.Equal(
            first.Subscription.EndAt.AddDays(seed.Plan1m.DurationDays).ToUnixTimeSeconds(),
            second.Subscription.EndAt.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task RecordCashPayment_PtWithPromo_ComputesCommissionOnFinalAmountAndEnforcesBr09()
    {
        var nowUtc = VietnamTime.NowUtc;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);
        var cashService = new CashPaymentService(db, new EventLogService(db));

        var result = await cashService.RecordCashPaymentAsync(
            seed.Staff1.Id,
            new CashPaymentRequest(
                MemberId: seed.Member.Id,
                PlanKind: "Pt",
                PtPackageId: seed.PtPackage.Id,
                AssignedPtId: seed.Pt1.Id,
                PromotionCode: "GIAM10"));

        Assert.Equal(4_500_000m, result.Invoice.FinalAmountVnd);
        Assert.Equal(seed.Pt1.Id, result.Subscription.AssignedPtId);
        Assert.Equal(seed.Pt1.Id, result.Subscription.SellerPtId);
        Assert.Equal(15m, result.Subscription.CommissionRateSnapshot);
        // 15% of 4,500,000 = 675,000 VNĐ (not 15% of 5,000,000)
        Assert.Equal(675_000m, result.CommissionAmountVnd);

        // BR-09 conflict when purchasing with a different PT while sessions remain
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            cashService.RecordCashPaymentAsync(
                seed.Staff1.Id,
                new CashPaymentRequest(
                    MemberId: seed.Member.Id,
                    PlanKind: "Pt",
                    PtPackageId: seed.PtPackage.Id,
                    AssignedPtId: seed.Pt2.Id)));

        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public async Task RecordCashPayment_LockedMember_Returns403()
    {
        var nowUtc = VietnamTime.NowUtc;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);
        seed.Member.IsLocked = true;
        await db.SaveChangesAsync();

        var cashService = new CashPaymentService(db, new EventLogService(db));
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            cashService.RecordCashPaymentAsync(
                seed.Staff1.Id,
                new CashPaymentRequest(
                    MemberId: seed.Member.Id,
                    PlanKind: "Hv",
                    MembershipPlanId: seed.Plan3m.Id)));

        Assert.Equal(403, ex.StatusCode);
    }

    [Fact]
    public async Task DailyReconciliation_RespectsVietnamTimezoneBoundaryAndStaffFilter()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);

        var day22Receipt = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan1m.Id,
            OriginalAmountVnd = 1_000_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.Cash,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = "CASH-DAY22-A",
            StaffId = seed.Staff1.Id,
            // 2026-12-22 15:00:00Z = 2026-12-22 22:00:00+07:00
            PaidAt = new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero),
            ExpiresAt = nowUtc,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var lateNightUtcReceipt = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan3m.Id,
            OriginalAmountVnd = 2_700_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 2_700_000m,
            PaymentMethod = PaymentMethod.Cash,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = "CASH-DAY23-LATEUTC",
            StaffId = seed.Staff2.Id,
            // 2026-12-22 18:00:00Z = 2026-12-23 01:00:00+07:00 -> thuộc ngày 2026-12-23!
            PaidAt = new DateTimeOffset(2026, 12, 22, 18, 0, 0, TimeSpan.Zero),
            ExpiresAt = nowUtc,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var vnPayReceipt = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan1m.Id,
            OriginalAmountVnd = 1_000_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 1_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = "SF-VNPAY-IGNORED",
            PaidAt = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero),
            ExpiresAt = nowUtc,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pendingCashReceipt = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan1m.Id,
            OriginalAmountVnd = 500_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 500_000m,
            PaymentMethod = PaymentMethod.Cash,
            Status = InvoiceStatus.Pending,
            VnpTxnRef = "CASH-PENDING-IGNORED",
            StaffId = seed.Staff1.Id,
            PaidAt = new DateTimeOffset(2026, 12, 22, 11, 0, 0, TimeSpan.Zero),
            ExpiresAt = nowUtc,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Invoices.AddRange(day22Receipt, lateNightUtcReceipt, vnPayReceipt, pendingCashReceipt);
        await db.SaveChangesAsync();

        var cashService = new CashPaymentService(db, new EventLogService(db));

        var recon22 = await cashService.GetDailyReconciliationAsync(new DateOnly(2026, 12, 22));
        Assert.Equal(1, recon22.TotalCount);
        Assert.Equal(1_000_000m, recon22.TotalCashVnd);
        Assert.Single(recon22.Receipts);
        Assert.Equal("CASH-DAY22-A", recon22.Receipts[0].VnpTxnRef);
        Assert.Single(recon22.StaffBreakdown);
        Assert.Equal("Lễ Tân An", recon22.StaffBreakdown[0].StaffName);

        var recon23 = await cashService.GetDailyReconciliationAsync(new DateOnly(2026, 12, 23));
        Assert.Equal(1, recon23.TotalCount);
        Assert.Equal(2_700_000m, recon23.TotalCashVnd);
        Assert.Single(recon23.Receipts);
        Assert.Equal("CASH-DAY23-LATEUTC", recon23.Receipts[0].VnpTxnRef);

        var recon23Filtered = await cashService.GetDailyReconciliationAsync(
            new DateOnly(2026, 12, 23),
            seed.Staff1.Id);
        Assert.Equal(0, recon23Filtered.TotalCount);
        Assert.Equal(0m, recon23Filtered.TotalCashVnd);
    }

    [Fact]
    public async Task Freeze_Validations_RejectInvalidCases()
    {
        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);

        var sub1m = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan1m.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(25),
            DurationMonthsSnapshot = 1,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var sub3m = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan3m.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(85),
            DurationMonthsSnapshot = 3,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var subPt = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.PtPackage.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(55),
            TotalSessions = 10,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 15m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Subscriptions.AddRange(sub1m, sub3m, subPt);
        await db.SaveChangesAsync();

        var service = new SubscriptionActionService(db, new EventLogService(db), [], []);

        // 1-month HV rejected (400)
        var ex1m = await Assert.ThrowsAsync<DomainException>(() =>
            service.FreezeSubscriptionAsync(
                sub1m.Id,
                seed.Staff1.Id,
                new FreezeSubscriptionRequest(todayVn, todayVn.AddDays(4))));
        Assert.Equal(400, ex1m.StatusCode);

        // PT package rejected (400)
        var exPt = await Assert.ThrowsAsync<DomainException>(() =>
            service.FreezeSubscriptionAsync(
                subPt.Id,
                seed.Staff1.Id,
                new FreezeSubscriptionRequest(todayVn, todayVn.AddDays(4))));
        Assert.Equal(400, exPt.StatusCode);

        // > 30 days rejected (400): inclusive 31 days
        var exDays = await Assert.ThrowsAsync<DomainException>(() =>
            service.FreezeSubscriptionAsync(
                sub3m.Id,
                seed.Staff1.Id,
                new FreezeSubscriptionRequest(todayVn, todayVn.AddDays(30))));
        Assert.Equal(400, exDays.StatusCode);

        // Start date in past rejected (400)
        var exPast = await Assert.ThrowsAsync<DomainException>(() =>
            service.FreezeSubscriptionAsync(
                sub3m.Id,
                seed.Staff1.Id,
                new FreezeSubscriptionRequest(todayVn.AddDays(-1), todayVn.AddDays(2))));
        Assert.Equal(400, exPast.StatusCode);

        // Second freeze rejected (409)
        sub3m.FreezeUsed = true;
        await db.SaveChangesAsync();
        var exSecond = await Assert.ThrowsAsync<DomainException>(() =>
            service.FreezeSubscriptionAsync(
                sub3m.Id,
                seed.Staff1.Id,
                new FreezeSubscriptionRequest(todayVn, todayVn.AddDays(4))));
        Assert.Equal(409, exSecond.StatusCode);
    }

    [Fact]
    public async Task Freeze_HookConflict_Throws409WithoutMutatingSubscription()
    {
        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);

        var originalEnd = nowUtc.AddDays(85);
        var sub3m = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan3m.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = originalEnd,
            DurationMonthsSnapshot = 3,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Subscriptions.Add(sub3m);
        await db.SaveChangesAsync();

        var hook = new RecordingFreezeHook
        {
            ExceptionToThrow = new DomainException("APPROVED_BOOKING_CONFLICT", "Có lịch PT đã duyệt.", 409)
        };
        var service = new SubscriptionActionService(db, new EventLogService(db), [hook], []);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.FreezeSubscriptionAsync(
                sub3m.Id,
                seed.Staff1.Id,
                new FreezeSubscriptionRequest(todayVn, todayVn.AddDays(9))));

        Assert.Equal(409, ex.StatusCode);
        Assert.Equal(1, hook.CallCount);

        var reloaded = await db.Subscriptions.SingleAsync(s => s.Id == sub3m.Id);
        Assert.Equal(SubscriptionRecordStatus.Active, reloaded.Status);
        Assert.False(reloaded.FreezeUsed);
        Assert.Equal(originalEnd, reloaded.EndAt);
        Assert.Empty(await db.FreezeRecords.ToListAsync());
    }

    [Fact]
    public async Task FreezeAndEarlyUnfreeze_InvokesHookCompensatesActualDaysAndKeepsAccountUnlocked()
    {
        var nowUtc = VietnamTime.NowUtc;
        var todayVn = VietnamTime.Today;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);

        var originalEnd = nowUtc.AddDays(85);
        var sub3m = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Hv,
            MembershipPlanId = seed.Plan3m.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = originalEnd,
            DurationMonthsSnapshot = 3,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Subscriptions.Add(sub3m);
        await db.SaveChangesAsync();

        var hook = new RecordingFreezeHook();
        var service = new SubscriptionActionService(db, new EventLogService(db), [hook], []);

        // 10 inclusive days: today .. today+9
        var freezeRes = await service.FreezeSubscriptionAsync(
            sub3m.Id,
            seed.Staff1.Id,
            new FreezeSubscriptionRequest(todayVn, todayVn.AddDays(9), "Đi công tác"));

        Assert.Equal(1, hook.CallCount);
        Assert.Equal(seed.Member.Id, hook.LastMemberId);
        Assert.Equal(sub3m.Id, hook.LastSubscriptionId);
        Assert.Equal(todayVn, hook.LastFromDate);
        Assert.Equal(todayVn.AddDays(9), hook.LastToDate);
        Assert.Equal("Frozen", freezeRes.Subscription.Status);
        Assert.True(freezeRes.Subscription.FreezeUsed);
        Assert.Equal(10, freezeRes.FreezeRecord.ActualDays);
        Assert.Equal("Active", freezeRes.FreezeRecord.Status);
        Assert.Equal(originalEnd.AddDays(10), freezeRes.Subscription.EndAt);

        // Tuyệt đối không động vào User.IsLocked (BR-12)
        var member = await db.Users.SingleAsync(u => u.Id == seed.Member.Id);
        Assert.False(member.IsLocked);

        // Giả lập bảo lưu bắt đầu từ 4 ngày trước để kiểm thử mở lại sớm đúng số ngày thực tế
        var freezeRecord = await db.FreezeRecords.SingleAsync(f => f.Id == freezeRes.FreezeRecord.Id);
        freezeRecord.StartDate = todayVn.AddDays(-4);
        freezeRecord.EndDate = todayVn.AddDays(5);
        await db.SaveChangesAsync();

        var unfreezeRes = await service.UnfreezeSubscriptionAsync(sub3m.Id, seed.Staff1.Id);

        Assert.Equal("Active", unfreezeRes.Subscription.Status);
        Assert.Null(unfreezeRes.Subscription.FrozenAt);
        Assert.Equal("Completed", unfreezeRes.FreezeRecord.Status);
        Assert.NotNull(unfreezeRes.FreezeRecord.UnfrozenAt);
        Assert.Equal(4, unfreezeRes.FreezeRecord.ActualDays);
        // Originally extended +10, only 4 days elapsed -> rolled back 6 -> originalEnd + 4 days
        Assert.Equal(originalEnd.AddDays(4), unfreezeRes.Subscription.EndAt);
    }

    [Fact]
    public async Task SwitchPt_UpdatesAssignedPtAndCommissionToNewPtAndInvokesHook()
    {
        var nowUtc = VietnamTime.NowUtc;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);

        var ptInvoice = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Pt,
            PtPackageId = seed.PtPackage.Id,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            OriginalAmountVnd = 5_000_000m,
            DiscountAmountVnd = 0m,
            FinalAmountVnd = 5_000_000m,
            PaymentMethod = PaymentMethod.Cash,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = "CASH-SWITCH-TEST",
            PaidAt = nowUtc.AddDays(-5),
            ExpiresAt = nowUtc.AddDays(-4),
            CreatedAt = nowUtc.AddDays(-5),
            UpdatedAt = nowUtc.AddDays(-5)
        };
        db.Invoices.Add(ptInvoice);

        var ptSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.PtPackage.Id,
            InvoiceId = ptInvoice.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(55),
            TotalSessions = 10,
            UsedSessions = 2,
            HeldSessions = 1,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 12m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Subscriptions.Add(ptSub);
        await db.SaveChangesAsync();

        var hook = new RecordingPtReassignmentHook();
        var service = new SubscriptionActionService(db, new EventLogService(db), [], [hook]);

        var res = await service.SwitchPtAsync(
            ptSub.Id,
            seed.Staff1.Id,
            new SwitchPtRequest(seed.Pt2.Id, "PT cũ nghỉ phép dài hạn"));

        Assert.Equal(seed.Pt2.Id, res.Subscription.AssignedPtId);
        Assert.Equal("HLV Hai", res.Subscription.AssignedPtName);
        // Cập nhật hoa hồng gói PT sang PT mới (override gói = 15%, nếu không có override thì lấy % của PT2 = 8%)
        Assert.Equal(seed.Pt2.Id, res.Subscription.SellerPtId);
        Assert.Equal(15m, res.Subscription.CommissionRateSnapshot);

        var updatedInvoice = await db.Invoices.SingleAsync(i => i.Id == ptInvoice.Id);
        Assert.Equal(seed.Pt2.Id, updatedInvoice.SellerPtId);
        Assert.Equal(seed.Pt2.Id, updatedInvoice.AssignedPtId);

        Assert.Equal(seed.Pt1.Id, res.Reassignment.OldPtId);
        Assert.Equal("HLV Một", res.Reassignment.OldPtName);
        Assert.Equal(seed.Pt2.Id, res.Reassignment.NewPtId);
        Assert.Equal("HLV Hai", res.Reassignment.NewPtName);
        Assert.Equal(seed.Staff1.Id, res.Reassignment.ActorId);

        Assert.Equal(1, hook.CallCount);
        Assert.Equal(ptSub.Id, hook.LastSubscriptionId);
        Assert.Equal(seed.Member.Id, hook.LastMemberId);
        Assert.Equal(seed.Pt1.Id, hook.LastOldPtId);
        Assert.Equal(seed.Pt2.Id, hook.LastNewPtId);

        var savedReassignment = await db.PtReassignments.SingleAsync();
        Assert.Equal(ptSub.Id, savedReassignment.SubscriptionId);
        Assert.Equal("PT cũ nghỉ phép dài hạn", savedReassignment.Reason);
    }

    [Fact]
    public async Task SwitchPt_RejectsEmptyReasonSamePtAndDepletedPackage()
    {
        var nowUtc = VietnamTime.NowUtc;
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, nowUtc);

        var ptSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.PtPackage.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(55),
            TotalSessions = 10,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 15m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Subscriptions.Add(ptSub);
        await db.SaveChangesAsync();

        var service = new SubscriptionActionService(db, new EventLogService(db), [], []);

        var exReason = await Assert.ThrowsAsync<DomainException>(() =>
            service.SwitchPtAsync(ptSub.Id, seed.Staff1.Id, new SwitchPtRequest(seed.Pt2.Id, "   ")));
        Assert.Equal(400, exReason.StatusCode);

        var exSame = await Assert.ThrowsAsync<DomainException>(() =>
            service.SwitchPtAsync(ptSub.Id, seed.Staff1.Id, new SwitchPtRequest(seed.Pt1.Id, "Test")));
        Assert.Equal(400, exSame.StatusCode);

        ptSub.UsedSessions = 10;
        await db.SaveChangesAsync();
        var exDepleted = await Assert.ThrowsAsync<DomainException>(() =>
            service.SwitchPtAsync(ptSub.Id, seed.Staff1.Id, new SwitchPtRequest(seed.Pt2.Id, "Hết buổi")));
        Assert.Equal(400, exDepleted.StatusCode);
    }
}

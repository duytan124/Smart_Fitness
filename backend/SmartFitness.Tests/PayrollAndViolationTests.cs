using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.DTOs.Payroll;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class PayrollAndViolationTests
{
    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"payroll_violations_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static DateTimeOffset VietnamAt(int year, int month, int day, int hour, int minute = 0)
    {
        var dt = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        var offset = VietnamTime.TimeZone.GetUtcOffset(dt);
        return new DateTimeOffset(dt, offset).ToUniversalTime();
    }

    private sealed record SeedData(
        User Member,
        User Pt1,
        User Pt2,
        User Admin,
        PtProfile Pt1Profile,
        PtProfile Pt2Profile,
        PtPackage Package);

    private static async Task<SeedData> SeedBaseAsync(
        SmartFitnessDbContext db,
        decimal pt1Base = 5_000_000m,
        decimal pt1Rate = 300_000m,
        decimal pt1Commission = 10m,
        decimal pt2Base = 4_000_000m,
        decimal pt2Rate = 250_000m,
        decimal pt2Commission = 8m)
    {
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "member-pay@test.local",
            FullName = "Nguyễn Hội Viên",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt1 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt1-pay@test.local",
            FullName = "Trần Minh PT1",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt2 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt2-pay@test.local",
            FullName = "Lê Hoàng PT2",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin-pay@test.local",
            FullName = "Quản Trị Viên",
            PasswordHash = "hash",
            Role = UserRole.Admin,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pt1Profile = new PtProfile
        {
            UserId = pt1.Id,
            Tier = PtTier.Senior,
            BaseSalaryVnd = pt1Base,
            SessionRateVnd = pt1Rate,
            CommissionPercent = pt1Commission,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt2Profile = new PtProfile
        {
            UserId = pt2.Id,
            Tier = PtTier.Junior,
            BaseSalaryVnd = pt2Base,
            SessionRateVnd = pt2Rate,
            CommissionPercent = pt2Commission,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var pkg = new PtPackage
        {
            Id = Guid.NewGuid(),
            Name = "Gói PT 20 buổi",
            TotalSessions = 20,
            ValidityDays = 90,
            PriceVnd = 10_000_000m,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(member, pt1, pt2, admin);
        db.PtProfiles.AddRange(pt1Profile, pt2Profile);
        db.PtPackages.Add(pkg);
        await db.SaveChangesAsync();

        return new SeedData(member, pt1, pt2, admin, pt1Profile, pt2Profile, pkg);
    }

    [Fact]
    public void PtViolationRules_ComputesPointsRiskAndYearMonthBoundaries()
    {
        Assert.Equal(0.5m, PtViolationRules.PointsFor(PtViolationType.CancelGe3h));
        Assert.Equal(1.0m, PtViolationRules.PointsFor(PtViolationType.CancelLt3h));
        Assert.Equal(2.0m, PtViolationRules.PointsFor(PtViolationType.PtNoShow));

        Assert.Equal(PtViolationRules.RiskNormal, PtViolationRules.ComputeRiskLevel(0m));
        Assert.Equal(PtViolationRules.RiskNormal, PtViolationRules.ComputeRiskLevel(1.5m));
        Assert.Equal(PtViolationRules.RiskWarning, PtViolationRules.ComputeRiskLevel(2.0m));
        Assert.Equal(PtViolationRules.RiskWarning, PtViolationRules.ComputeRiskLevel(2.5m));
        Assert.Equal(PtViolationRules.RiskHighRisk, PtViolationRules.ComputeRiskLevel(3.0m));
        Assert.Equal(PtViolationRules.RiskHighRisk, PtViolationRules.ComputeRiskLevel(4.5m));

        var (startUtc, endUtc) = PtViolationRules.ParseYearMonth("2026-03");
        Assert.Equal(VietnamAt(2026, 3, 1, 0, 0), startUtc);
        Assert.Equal(VietnamAt(2026, 4, 1, 0, 0), endUtc);
        Assert.Equal(new DateTimeOffset(2026, 2, 28, 17, 0, 0, TimeSpan.Zero), startUtc);
        Assert.Equal(new DateTimeOffset(2026, 3, 31, 17, 0, 0, TimeSpan.Zero), endUtc);

        var ex1 = Assert.Throws<DomainException>(() => PtViolationRules.ParseYearMonth("2026-13"));
        Assert.Equal(400, ex1.StatusCode);
        var ex2 = Assert.Throws<DomainException>(() => PtViolationRules.ParseYearMonth("03/2026"));
        Assert.Equal(400, ex2.StatusCode);
        var ex3 = Assert.Throws<DomainException>(() => PtViolationRules.ParseYearMonth(""));
        Assert.Equal(400, ex3.StatusCode);
    }

    [Fact]
    public async Task BR20_SessionRateSnapshot_PreservedWhenPtProfileRateChanges()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(db, pt1Base: 5_000_000m, pt1Rate: 300_000m);

        var sub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.Package.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = VietnamAt(2026, 3, 1, 8),
            EndAt = VietnamAt(2026, 6, 1, 8),
            TotalSessions = 10,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 10m,
            CreatedAt = VietnamAt(2026, 3, 1, 8),
            UpdatedAt = VietnamAt(2026, 3, 1, 8)
        };

        var booking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = VietnamAt(2026, 3, 10, 9),
            EndAt = VietnamAt(2026, 3, 10, 11),
            Status = PtBookingStatus.Completed,
            SessionRateSnapshotVnd = 300_000m,
            HoldSessionActive = false,
            CreatedAt = VietnamAt(2026, 3, 9, 9),
            UpdatedAt = VietnamAt(2026, 3, 10, 11)
        };

        // Buổi đặt lúc 01:00 sáng 01/04 giờ VN (18:00 UTC 31/03) phải thuộc tháng 04, KHÔNG thuộc tháng 03.
        var aprilBoundaryBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = new DateTimeOffset(2026, 3, 31, 18, 0, 0, TimeSpan.Zero),
            EndAt = new DateTimeOffset(2026, 3, 31, 20, 0, 0, TimeSpan.Zero),
            Status = PtBookingStatus.Completed,
            SessionRateSnapshotVnd = 300_000m,
            HoldSessionActive = false,
            CreatedAt = VietnamAt(2026, 3, 25, 9),
            UpdatedAt = new DateTimeOffset(2026, 3, 31, 20, 0, 0, TimeSpan.Zero)
        };

        db.Subscriptions.Add(sub);
        db.PtBookings.AddRange(booking, aprilBoundaryBooking);

        // Tăng đơn giá hiện tại của PT1 từ 300.000 lên 500.000 sau khi đã đặt buổi tập.
        seed.Pt1Profile.SessionRateVnd = 500_000m;
        await db.SaveChangesAsync();

        var payrollService = new PayrollService(db, new EventLogService(db));
        var marchPeriods = await payrollService.GenerateMonthlyPayrollAsync("2026-03", seed.Admin.Id);
        var pt1March = Assert.Single(marchPeriods, p => p.PtId == seed.Pt1.Id);

        Assert.Equal(1, pt1March.PayableSessionsCount);
        Assert.Equal(300_000m, pt1March.SessionPayVnd);
        Assert.Equal(5_300_000m, pt1March.TotalVnd);
        Assert.Contains(pt1March.Lines, l => l.Kind == nameof(PayrollLineKind.Session) && l.AmountVnd == 300_000m);

        var aprilPeriods = await payrollService.GenerateMonthlyPayrollAsync("2026-04", seed.Admin.Id);
        var pt1April = Assert.Single(aprilPeriods, p => p.PtId == seed.Pt1.Id);
        Assert.Equal(1, pt1April.PayableSessionsCount);
        Assert.Equal(300_000m, pt1April.SessionPayVnd);
    }

    [Fact]
    public async Task SwitchPt_TransfersPackageCommissionToNewPt_AndSessionsPayNewPt()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(
            db,
            pt1Base: 5_000_000m, pt1Rate: 300_000m, pt1Commission: 10m,
            pt2Base: 4_000_000m, pt2Rate: 250_000m, pt2Commission: 8m);

        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PlanKind = SubscriptionKind.Pt,
            PtPackageId = seed.Package.Id,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            OriginalAmountVnd = 10_000_000m,
            DiscountAmountVnd = 2_000_000m,
            FinalAmountVnd = 8_000_000m,
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Paid,
            VnpTxnRef = "TXN-X03-001",
            PaidAt = VietnamAt(2026, 3, 5, 10),
            ExpiresAt = VietnamAt(2026, 3, 5, 10, 15),
            CreatedAt = VietnamAt(2026, 3, 5, 9, 55),
            UpdatedAt = VietnamAt(2026, 3, 5, 10)
        };

        var subscription = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.Package.Id,
            InvoiceId = invoice.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = VietnamTime.NowUtc.AddDays(-5),
            EndAt = VietnamTime.NowUtc.AddDays(85),
            TotalSessions = 20,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 10m,
            DurationMonthsSnapshot = 3,
            CreatedAt = VietnamAt(2026, 3, 5, 10),
            UpdatedAt = VietnamAt(2026, 3, 5, 10)
        };

        db.Invoices.Add(invoice);
        db.Subscriptions.Add(subscription);
        await db.SaveChangesAsync();

        // Thực hiện đổi PT phụ trách sang PT2 qua SubscriptionActionService -> cập nhật hoa hồng cho PT2.
        var actionService = new SubscriptionActionService(db, new EventLogService(db), [], []);
        await actionService.SwitchPtAsync(
            subscription.Id,
            seed.Admin.Id,
            new SwitchPtRequest(seed.Pt2.Id, "Hội viên xin đổi khung giờ tập cùng PT2"));

        // Buổi tập sau khi đổi PT do PT2 dạy.
        var pt2Booking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt2.Id,
            SubscriptionId = subscription.Id,
            StartAt = VietnamAt(2026, 3, 12, 14),
            EndAt = VietnamAt(2026, 3, 12, 16),
            Status = PtBookingStatus.Completed,
            SessionRateSnapshotVnd = 250_000m,
            HoldSessionActive = false,
            CreatedAt = VietnamAt(2026, 3, 11, 10),
            UpdatedAt = VietnamAt(2026, 3, 12, 16)
        };
        db.PtBookings.Add(pt2Booking);
        await db.SaveChangesAsync();

        var payrollService = new PayrollService(db, new EventLogService(db));
        var periods = await payrollService.GenerateMonthlyPayrollAsync("2026-03", seed.Admin.Id);

        var pt1Period = Assert.Single(periods, p => p.PtId == seed.Pt1.Id);
        var pt2Period = Assert.Single(periods, p => p.PtId == seed.Pt2.Id);

        // PT1 không còn nhận hoa hồng của gói đã chuyển sang PT2.
        Assert.Equal(0m, pt1Period.CommissionVnd);
        Assert.Equal(0, pt1Period.PayableSessionsCount);
        Assert.Equal(5_000_000m, pt1Period.TotalVnd);

        // PT2 nhận 8% hoa hồng trên số tiền THỰC THU 8.000.000 = 640.000 + tiền buổi dạy 250.000.
        Assert.Equal(640_000m, pt2Period.CommissionVnd);
        Assert.Contains(pt2Period.Lines, l => l.Kind == nameof(PayrollLineKind.Commission) && l.InvoiceId == invoice.Id && l.AmountVnd == 640_000m);
        Assert.Equal(1, pt2Period.PayableSessionsCount);
        Assert.Equal(250_000m, pt2Period.SessionPayVnd);
        Assert.Equal(4_890_000m, pt2Period.TotalVnd);
    }

    [Fact]
    public async Task BR21_LockedPeriodIsImmutable_AndCarryoverAdjustmentAppliesToNextMonth()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(db, pt1Base: 5_000_000m, pt1Rate: 300_000m);

        var eventLog = new EventLogService(db);
        var payrollService = new PayrollService(db, eventLog);

        var march = await payrollService.GenerateMonthlyPayrollAsync("2026-03", seed.Admin.Id);
        var pt1March = Assert.Single(march, p => p.PtId == seed.Pt1.Id);
        Assert.Equal(nameof(PayrollPeriodStatus.Draft), pt1March.Status);
        Assert.Equal(5_000_000m, pt1March.TotalVnd);

        // Chốt kỳ 2026-03.
        var locked = await payrollService.LockPayrollPeriodAsync(pt1March.Id, seed.Admin.Id);
        Assert.Equal(nameof(PayrollPeriodStatus.Locked), locked.Status);
        Assert.NotNull(locked.LockedAt);
        Assert.Equal(seed.Admin.Id, locked.LockedByUserId);

        // Chốt lại lần 2 bị chặn 409.
        var doubleLockEx = await Assert.ThrowsAsync<DomainException>(() =>
            payrollService.LockPayrollPeriodAsync(pt1March.Id, seed.Admin.Id));
        Assert.Equal(409, doubleLockEx.StatusCode);

        // Thay đổi lương cơ bản & thêm buổi tập trong tháng 03 sau khi chốt, regenerate không được ghi đè kỳ đã chốt.
        seed.Pt1Profile.BaseSalaryVnd = 9_000_000m;
        var sub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = VietnamAt(2026, 3, 1, 8),
            EndAt = VietnamAt(2026, 6, 1, 8),
            TotalSessions = 10,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CreatedAt = VietnamAt(2026, 3, 1, 8),
            UpdatedAt = VietnamAt(2026, 3, 1, 8)
        };
        db.Subscriptions.Add(sub);
        db.PtBookings.Add(new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = VietnamAt(2026, 3, 20, 9),
            EndAt = VietnamAt(2026, 3, 20, 11),
            Status = PtBookingStatus.Completed,
            SessionRateSnapshotVnd = 300_000m,
            CreatedAt = VietnamAt(2026, 3, 19, 9),
            UpdatedAt = VietnamAt(2026, 3, 20, 11)
        });
        await db.SaveChangesAsync();

        var regenerated = await payrollService.GenerateMonthlyPayrollAsync("2026-03", seed.Admin.Id);
        var pt1MarchAfter = Assert.Single(regenerated, p => p.PtId == seed.Pt1.Id);
        Assert.Equal(nameof(PayrollPeriodStatus.Locked), pt1MarchAfter.Status);
        Assert.Equal(5_000_000m, pt1MarchAfter.BaseSalaryVnd);
        Assert.Equal(0, pt1MarchAfter.PayableSessionsCount);
        Assert.Equal(5_000_000m, pt1MarchAfter.TotalVnd);

        // Ghi bù trừ trực tiếp vào kỳ 2026-03 đã chốt phải bị chặn 409.
        var lockedAdjEx = await Assert.ThrowsAsync<DomainException>(() =>
            payrollService.AddCarryoverAdjustmentAsync(
                new AddAdjustmentRequest(seed.Pt1.Id, "2026-03", 300_000m, "Bù buổi sót"),
                seed.Admin.Id));
        Assert.Equal(409, lockedAdjEx.StatusCode);

        // Ghi bù trừ số tiền 0 hoặc thiếu lý do bị chặn 400.
        var zeroAdjEx = await Assert.ThrowsAsync<DomainException>(() =>
            payrollService.AddCarryoverAdjustmentAsync(
                new AddAdjustmentRequest(seed.Pt1.Id, "2026-04", 0m, "Không hợp lệ"),
                seed.Admin.Id));
        Assert.Equal(400, zeroAdjEx.StatusCode);

        var emptyDescEx = await Assert.ThrowsAsync<DomainException>(() =>
            payrollService.AddCarryoverAdjustmentAsync(
                new AddAdjustmentRequest(seed.Pt1.Id, "2026-04", 300_000m, "   "),
                seed.Admin.Id));
        Assert.Equal(400, emptyDescEx.StatusCode);

        // Ghi bù trừ vào kỳ kế tiếp 2026-04 chưa chốt -> cộng chính xác vào TotalVnd và được giữ nguyên khi Generate!
        var aprilWithAdj = await payrollService.AddCarryoverAdjustmentAsync(
            new AddAdjustmentRequest(seed.Pt1.Id, "2026-04", 300_000m, "Bù 1 buổi dạy ngày 20/03 sót kỳ trước"),
            seed.Admin.Id);
        Assert.Equal(nameof(PayrollPeriodStatus.Draft), aprilWithAdj.Status);
        Assert.Equal(300_000m, aprilWithAdj.AdjustmentVnd);
        Assert.Equal(9_300_000m, aprilWithAdj.TotalVnd);

        // Thêm khấu trừ âm (-100.000) và chạy lại GenerateMonthlyPayrollAsync cho tháng 04 -> giữ nguyên cả 2 dòng bù trừ.
        await payrollService.AddCarryoverAdjustmentAsync(
            new AddAdjustmentRequest(seed.Pt1.Id, "2026-04", -100_000m, "Khấu trừ sai sót chứng từ kỳ 03"),
            seed.Admin.Id);
        var aprilRegen = await payrollService.GenerateMonthlyPayrollAsync("2026-04", seed.Admin.Id);
        var pt1April = Assert.Single(aprilRegen, p => p.PtId == seed.Pt1.Id);
        Assert.Equal(200_000m, pt1April.AdjustmentVnd);
        Assert.Equal(9_200_000m, pt1April.TotalVnd);
        Assert.Equal(2, pt1April.Lines.Count(l => l.Kind == nameof(PayrollLineKind.Adjustment)));
    }

    [Fact]
    public async Task MemberNoShow_ExcludedWithin24hDisputeWindow_IncludedAfterWindowCloses()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(db, pt1Base: 0m, pt1Rate: 300_000m);

        var nowUtc = VietnamTime.NowUtc;
        var currentMonth = PtViolationRules.CurrentVietnamYearMonth();
        var (monthStartUtc, _) = PtViolationRules.ParseYearMonth(currentMonth);
        var sampleStart = monthStartUtc.AddDays(1).AddHours(9);

        var sub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = monthStartUtc,
            EndAt = monthStartUtc.AddMonths(3),
            TotalSessions = 10,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CreatedAt = monthStartUtc,
            UpdatedAt = monthStartUtc
        };

        var activeDisputeWindowBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = sampleStart,
            EndAt = sampleStart.AddHours(2),
            Status = PtBookingStatus.MemberNoShow,
            SessionRateSnapshotVnd = 300_000m,
            DisputeDeadlineAt = nowUtc.AddHours(6),
            CreatedAt = sampleStart.AddDays(-1),
            UpdatedAt = nowUtc
        };

        var closedDisputeWindowBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = sampleStart.AddHours(3),
            EndAt = sampleStart.AddHours(5),
            Status = PtBookingStatus.MemberNoShow,
            SessionRateSnapshotVnd = 300_000m,
            DisputeDeadlineAt = nowUtc.AddHours(-1),
            CreatedAt = sampleStart.AddDays(-1),
            UpdatedAt = nowUtc.AddHours(-25)
        };

        var lateCancelledBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = sampleStart.AddHours(6),
            EndAt = sampleStart.AddHours(8),
            Status = PtBookingStatus.LateCancelled,
            SessionRateSnapshotVnd = 300_000m,
            CreatedAt = sampleStart.AddDays(-1),
            UpdatedAt = nowUtc
        };

        db.Subscriptions.Add(sub);
        db.PtBookings.AddRange(activeDisputeWindowBooking, closedDisputeWindowBooking, lateCancelledBooking);
        await db.SaveChangesAsync();

        var payrollService = new PayrollService(db, new EventLogService(db));
        var periods = await payrollService.GenerateMonthlyPayrollAsync(currentMonth, seed.Admin.Id);
        var pt1Period = Assert.Single(periods, p => p.PtId == seed.Pt1.Id);

        // Chỉ tính 2 buổi: MemberNoShow đã hết hạn khiếu nại 24h + LateCancelled.
        Assert.Equal(2, pt1Period.PayableSessionsCount);
        Assert.Equal(600_000m, pt1Period.SessionPayVnd);
        Assert.DoesNotContain(pt1Period.Lines, l => l.BookingId == activeDisputeWindowBooking.Id);
        Assert.Contains(pt1Period.Lines, l => l.BookingId == closedDisputeWindowBooking.Id);
        Assert.Contains(pt1Period.Lines, l => l.BookingId == lateCancelledBooking.Id);
    }

    [Fact]
    public async Task TBD07_Violations_ThresholdsExplainWindowAndAdminWaive()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(db);
        var violationService = new PtViolationService(db, new EventLogService(db));

        var nowUtc = VietnamTime.NowUtc;
        // Ghi 2 vi phạm CancelGe3h (0.5 + 0.5) và 1 vi phạm CancelLt3h (1.0) => tổng 2.0 (Warning).
        await violationService.RecordAsync(seed.Pt1.Id, Guid.NewGuid(), "CancelGe3h", "Hủy sớm do bận việc", nowUtc.AddHours(-2));
        await violationService.RecordAsync(seed.Pt1.Id, Guid.NewGuid(), "CancelGe3h", "Hủy sớm lần 2", nowUtc.AddHours(-1));
        await violationService.RecordAsync(seed.Pt1.Id, Guid.NewGuid(), "CancelLt3h", "Hủy muộn < 3 giờ", nowUtc.AddHours(-3));

        var warningList = await violationService.ListViolationsAsync(seed.Pt1.Id);
        Assert.Equal(2.0m, warningList.TotalActivePoints);
        Assert.Equal(PtViolationRules.RiskWarning, warningList.HighestRiskLevel);

        // Thêm 1 vi phạm CancelLt3h quá hạn 24h -> tổng 3.0 -> HighRisk
        await violationService.RecordAsync(seed.Pt1.Id, Guid.NewGuid(), "CancelLt3h", "Hủy muộn hôm trước", nowUtc.AddHours(-26));
        var highRiskList = await violationService.ListViolationsAsync(seed.Pt1.Id);
        Assert.Equal(3.0m, highRiskList.TotalActivePoints);
        Assert.Equal(PtViolationRules.RiskHighRisk, highRiskList.HighestRiskLevel);

        var recentItem = highRiskList.Items.First(i => i.Reason == "Hủy sớm lần 2");
        var expiredItem = highRiskList.Items.First(i => i.Reason == "Hủy muộn hôm trước");

        // PT khác không được giải trình hộ (403).
        var wrongOwnerEx = await Assert.ThrowsAsync<DomainException>(() =>
            violationService.SubmitExplanationAsync(seed.Pt2.Id, recentItem.Id, "Giải trình thay"));
        Assert.Equal(403, wrongOwnerEx.StatusCode);

        // Giải trình rỗng (400).
        var emptyExplainEx = await Assert.ThrowsAsync<DomainException>(() =>
            violationService.SubmitExplanationAsync(seed.Pt1.Id, recentItem.Id, "   "));
        Assert.Equal(400, emptyExplainEx.StatusCode);

        // Giải trình trong 24h thành công.
        var explained = await violationService.SubmitExplanationAsync(seed.Pt1.Id, recentItem.Id, "Người thân nhập viện đột xuất.");
        Assert.Equal("Người thân nhập viện đột xuất.", explained.Explanation);
        Assert.NotNull(explained.ExplanationSubmittedAt);

        // Giải trình sau 24h bị chặn 400.
        var expiredExplainEx = await Assert.ThrowsAsync<DomainException>(() =>
            violationService.SubmitExplanationAsync(seed.Pt1.Id, expiredItem.Id, "Giải trình trễ"));
        Assert.Equal(400, expiredExplainEx.StatusCode);

        // Admin miễn trừ bắt buộc nhập lý do (400).
        var emptyWaiveEx = await Assert.ThrowsAsync<DomainException>(() =>
            violationService.WaiveViolationAsync(seed.Admin.Id, expiredItem.Id, " "));
        Assert.Equal(400, emptyWaiveEx.StatusCode);

        // Admin miễn trừ vi phạm 1.0đ -> điểm hiệu lực còn 2.0đ (giảm từ HighRisk về Warning).
        var waived = await violationService.WaiveViolationAsync(seed.Admin.Id, expiredItem.Id, "Đã xác minh giấy tờ bệnh viện");
        Assert.True(waived.IsWaived);
        Assert.Equal(seed.Admin.Id, waived.WaivedByUserId);
        Assert.Equal("Đã xác minh giấy tờ bệnh viện", waived.WaiveReason);

        var afterWaive = await violationService.ListViolationsAsync(seed.Pt1.Id);
        Assert.Equal(2.0m, afterWaive.TotalActivePoints);
        Assert.Equal(PtViolationRules.RiskWarning, afterWaive.HighestRiskLevel);

        // Miễn trừ lại bị chặn 409.
        var doubleWaiveEx = await Assert.ThrowsAsync<DomainException>(() =>
            violationService.WaiveViolationAsync(seed.Admin.Id, expiredItem.Id, "Lý do khác"));
        Assert.Equal(409, doubleWaiveEx.StatusCode);

        var logs = await db.EventLogs.ToListAsync();
        Assert.Contains(logs, l => l.Action == "PT_VIOLATION_RECORDED");
        Assert.Contains(logs, l => l.Action == "PT_VIOLATION_EXPLAINED");
        Assert.Contains(logs, l => l.Action == "PT_VIOLATION_WAIVED");
    }

    [Fact]
    public async Task Integration_PtBookingCancel_WritesDirectlyToViolationLedgerViaDi()
    {
        var services = new ServiceCollection();
        var dbName = $"payroll_di_{Guid.NewGuid():N}";
        services.AddDbContext<SmartFitnessDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IEventLogService, EventLogService>();
        services.AddScoped<ISubscriptionGateService, DatabaseSubscriptionGateService>();
        services.AddScoped<PtViolationService>();
        services.AddScoped<IPtViolationService>(sp => sp.GetRequiredService<PtViolationService>());
        services.AddScoped<IPtViolationRecorder>(sp => sp.GetRequiredService<PtViolationService>());
        services.AddScoped<IPtBookingService, PtBookingService>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SmartFitnessDbContext>();
        var bookingService = scope.ServiceProvider.GetRequiredService<IPtBookingService>();
        var violationService = scope.ServiceProvider.GetRequiredService<IPtViolationService>();

        var seed = await SeedBaseAsync(db);
        var nowUtc = VietnamTime.NowUtc;
        var sub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-1),
            EndAt = nowUtc.AddDays(30),
            TotalSessions = 10,
            UsedSessions = 0,
            HeldSessions = 1,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var booking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = sub.Id,
            StartAt = nowUtc.AddHours(2), // < 3 giờ -> CancelLt3h (1.0đ)
            EndAt = nowUtc.AddHours(4),
            Status = PtBookingStatus.Approved,
            SessionRateSnapshotVnd = 300_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc.AddHours(-5),
            UpdatedAt = nowUtc.AddHours(-4)
        };
        db.Subscriptions.Add(sub);
        db.PtBookings.Add(booking);
        await db.SaveChangesAsync();

        await bookingService.CancelAsync(seed.Pt1.Id, UserRole.PT, booking.Id, "Bận đột xuất không kịp báo sớm");

        var violations = await violationService.ListViolationsAsync(seed.Pt1.Id);
        var recorded = Assert.Single(violations.Items);
        Assert.Equal(booking.Id, recorded.BookingId);
        Assert.Equal(nameof(PtViolationType.CancelLt3h), recorded.ViolationType);
        Assert.Equal(1.0m, recorded.Points);
        Assert.Equal("Bận đột xuất không kịp báo sớm", recorded.Reason);
        Assert.True(recorded.IsExplanationWindowOpen);
    }

    [Fact]
    public async Task SwitchPt_CancelsOldPtPendingAndApprovedBookings_ReleasesHeldSessions_AndTransfersCommission()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(db);
        var nowUtc = VietnamTime.NowUtc;

        var subscription = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            Kind = SubscriptionKind.Pt,
            PtPackageId = seed.Package.Id,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-3),
            EndAt = nowUtc.AddDays(60),
            TotalSessions = 10,
            UsedSessions = 1,
            HeldSessions = 2,
            AssignedPtId = seed.Pt1.Id,
            SellerPtId = seed.Pt1.Id,
            CommissionRateSnapshot = 10m,
            CreatedAt = nowUtc.AddDays(-3),
            UpdatedAt = nowUtc.AddDays(-3)
        };

        var completedOldBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = subscription.Id,
            StartAt = nowUtc.AddDays(-1),
            EndAt = nowUtc.AddDays(-1).AddHours(2),
            Status = PtBookingStatus.Completed,
            SessionRateSnapshotVnd = 300_000m,
            HoldSessionActive = false,
            CreatedAt = nowUtc.AddDays(-2),
            UpdatedAt = nowUtc.AddDays(-1)
        };

        var pendingOldBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = subscription.Id,
            StartAt = nowUtc.AddDays(2),
            EndAt = nowUtc.AddDays(2).AddHours(2),
            Status = PtBookingStatus.Pending,
            SessionRateSnapshotVnd = 300_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var approvedOldBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = subscription.Id,
            StartAt = nowUtc.AddDays(4),
            EndAt = nowUtc.AddDays(4).AddHours(2),
            Status = PtBookingStatus.Approved,
            SessionRateSnapshotVnd = 300_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Subscriptions.Add(subscription);
        db.PtBookings.AddRange(completedOldBooking, pendingOldBooking, approvedOldBooking);
        await db.SaveChangesAsync();

        var actionService = new SubscriptionActionService(db, new EventLogService(db), [], []);
        var result = await actionService.SwitchPtAsync(
            subscription.Id,
            seed.Admin.Id,
            new SwitchPtRequest(seed.Pt2.Id, "Chuyển sang PT2 theo yêu cầu hội viên"));

        Assert.Equal(seed.Pt2.Id, result.Subscription.AssignedPtId);
        Assert.Equal(seed.Pt2.Id, result.Subscription.SellerPtId);
        Assert.Equal(8m, result.Subscription.CommissionRateSnapshot);
        Assert.Equal(0, result.Subscription.HeldSessions);
        Assert.Equal(1, result.Subscription.UsedSessions);

        var reloadedBookings = await db.PtBookings.ToDictionaryAsync(b => b.Id);
        Assert.Equal(PtBookingStatus.Completed, reloadedBookings[completedOldBooking.Id].Status);
        Assert.Equal(PtBookingStatus.Cancelled, reloadedBookings[pendingOldBooking.Id].Status);
        Assert.False(reloadedBookings[pendingOldBooking.Id].HoldSessionActive);
        Assert.Equal(PtBookingStatus.Cancelled, reloadedBookings[approvedOldBooking.Id].Status);
        Assert.False(reloadedBookings[approvedOldBooking.Id].HoldSessionActive);
    }

    [Fact]
    public async Task Payroll_SkipsInactivePtWithoutActivity_AndRejectsAdjustmentBelowZeroTotal()
    {
        await using var db = CreateDbContext();
        var seed = await SeedBaseAsync(db, pt1Base: 5_000_000m, pt2Base: 4_000_000m);
        seed.Pt2Profile.IsActive = false;
        await db.SaveChangesAsync();

        var payrollService = new PayrollService(db, new EventLogService(db));
        var periods = await payrollService.GenerateMonthlyPayrollAsync("2026-05", seed.Admin.Id);

        // PT2 đã ngưng hoạt động và không có buổi dạy/hoa hồng nên không sinh phiếu lương lương cứng.
        Assert.Single(periods);
        Assert.Equal(seed.Pt1.Id, periods[0].PtId);

        // Khấu trừ vượt tổng lương thực nhận bị từ chối 400.
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            payrollService.AddCarryoverAdjustmentAsync(
                new AddAdjustmentRequest(seed.Pt1.Id, "2026-05", -6_000_000m, "Khấu trừ quá mức"),
                seed.Admin.Id));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("ADJUSTMENT_EXCEEDS_TOTAL", ex.Code);
    }
}

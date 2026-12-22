using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class PtBookingLifecycleTests
{
    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"pt_lifecycle_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private sealed record RecordedViolation(
        Guid PtId,
        Guid? BookingId,
        string ViolationType,
        string Reason,
        DateTimeOffset OccurredAtUtc);

    private sealed class FakePtViolationRecorder : IPtViolationRecorder
    {
        public List<RecordedViolation> Items { get; } = [];

        public Task RecordAsync(
            Guid ptId,
            Guid? bookingId,
            string violationType,
            string reason,
            DateTimeOffset occurredAtUtc,
            CancellationToken ct = default)
        {
            Items.Add(new RecordedViolation(ptId, bookingId, violationType, reason, occurredAtUtc));
            return Task.CompletedTask;
        }
    }

    private sealed record SeedContext(
        User Member,
        User OtherMember,
        User Pt1,
        User Pt2,
        User Admin,
        Subscription HvSubscription,
        Subscription PtSubscription);

    private static DateTimeOffset VietnamAt(DateOnly date, int hour, int minute = 0)
    {
        var dt = date.ToDateTime(new TimeOnly(hour, minute));
        var offset = VietnamTime.TimeZone.GetUtcOffset(dt);
        return new DateTimeOffset(dt, offset).ToUniversalTime();
    }

    private static async Task<SeedContext> SeedAsync(
        SmartFitnessDbContext db,
        int totalSessions = 10,
        int usedSessions = 0,
        int heldSessions = 0)
    {
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "member-lc@test.local",
            FullName = "Nguyễn Hội Viên",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var otherMember = new User
        {
            Id = Guid.NewGuid(),
            Email = "other-member-lc@test.local",
            FullName = "Lê Hội Viên Khác",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt1 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt1-lc@test.local",
            FullName = "Trần Huấn Luyện",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt2 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt2-lc@test.local",
            FullName = "Phạm Huấn Luyện",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin-lc@test.local",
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
            BaseSalaryVnd = 8_000_000m,
            SessionRateVnd = 350_000m,
            CommissionPercent = 12m,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        var hvSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-10),
            EndAt = nowUtc.AddMonths(6),
            DurationMonthsSnapshot = 6,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var ptSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-10),
            EndAt = nowUtc.AddDays(60),
            TotalSessions = totalSessions,
            UsedSessions = usedSessions,
            HeldSessions = heldSessions,
            AssignedPtId = pt1.Id,
            SellerPtId = pt1.Id,
            CommissionRateSnapshot = 12m,
            DurationMonthsSnapshot = 2,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(member, otherMember, pt1, pt2, admin);
        db.PtProfiles.Add(pt1Profile);
        db.Subscriptions.AddRange(hvSub, ptSub);
        await db.SaveChangesAsync();

        return new SeedContext(member, otherMember, pt1, pt2, admin, hvSub, ptSub);
    }

    private static PtBooking CreateBookingEntity(
        SeedContext seed,
        PtBookingStatus status,
        DateTimeOffset startAt,
        bool holdActive = true)
    {
        var nowUtc = VietnamTime.NowUtc;
        return new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = startAt,
            EndAt = BookingSlotRules.ComputeEndAt(startAt),
            Status = status,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = holdActive,
            CreatedAt = nowUtc.AddDays(-1),
            UpdatedAt = nowUtc.AddDays(-1)
        };
    }

    private static PtBookingService CreateService(
        SmartFitnessDbContext db,
        FakePtViolationRecorder? recorder = null) =>
        new(
            db,
            new DatabaseSubscriptionGateService(db),
            new EventLogService(db),
            recorder is null ? [] : [recorder]);

    [Fact]
    public void StateMachine_EnforcesTimeWindows()
    {
        var now = VietnamTime.NowUtc;

        Assert.True(PtBookingStateMachine.IsEarlyCancel(now.AddHours(3).AddMinutes(1), now));
        Assert.False(PtBookingStateMachine.IsEarlyCancel(now.AddHours(2).AddMinutes(59), now));

        Assert.False(PtBookingStateMachine.CanReportNoShow(now.AddMinutes(-14), now));
        Assert.True(PtBookingStateMachine.CanReportNoShow(now.AddMinutes(-15), now));

        Assert.False(PtBookingStateMachine.CanPtComplete(now.AddMinutes(1), now));
        Assert.True(PtBookingStateMachine.CanPtComplete(now.AddHours(-1), now));
        Assert.True(PtBookingStateMachine.CanPtComplete(now.AddHours(-24), now));
        Assert.False(PtBookingStateMachine.CanPtComplete(now.AddHours(-24).AddMinutes(-1), now));

        Assert.True(PtBookingStateMachine.CanDisputeMemberNoShow(now.AddMinutes(1), now));
        Assert.False(PtBookingStateMachine.CanDisputeMemberNoShow(now.AddMinutes(-1), now));
        Assert.False(PtBookingStateMachine.CanDisputeMemberNoShow(null, now));

        Assert.True(PtBookingStateMachine.CanDisputeOrConfirmCompletion(PtBookingStatus.PtCompletedPendingMember));
        Assert.False(PtBookingStateMachine.CanDisputeOrConfirmCompletion(PtBookingStatus.Approved));
    }

    [Fact]
    public async Task X06_1_MemberCancelGe3h_Cancelled_NoSessionLost()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 10, usedSessions: 0, heldSessions: 2);
        var pending = CreateBookingEntity(seed, PtBookingStatus.Pending, VietnamTime.NowUtc.AddHours(1));
        var approved = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(4));
        db.PtBookings.AddRange(pending, approved);
        await db.SaveChangesAsync();

        var service = CreateService(db);

        // Member canceling Pending always free even < 3h
        var r1 = await service.CancelAsync(seed.Member.Id, UserRole.Member, pending.Id, "Đổi kế hoạch");
        Assert.Equal(nameof(PtBookingStatus.Cancelled), r1.Status);
        Assert.False(r1.HoldSessionActive);

        // Member canceling Approved >= 3h is free
        var r2 = await service.CancelAsync(seed.Member.Id, UserRole.Member, approved.Id, "Bận việc riêng");
        Assert.Equal(nameof(PtBookingStatus.Cancelled), r2.Status);
        Assert.False(r2.HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, sub.HeldSessions);
        Assert.Equal(0, sub.UsedSessions);
    }

    [Fact]
    public async Task X06_2_MemberCancelLt3h_LateCancelled_ConsumesOneSession()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 1, usedSessions: 0, heldSessions: 1);
        var approved = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(2));
        db.PtBookings.Add(approved);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var res = await service.CancelAsync(seed.Member.Id, UserRole.Member, approved.Id, "Kẹt xe");

        Assert.Equal(nameof(PtBookingStatus.LateCancelled), res.Status);
        Assert.False(res.HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, sub.HeldSessions);
        Assert.Equal(1, sub.UsedSessions);
        Assert.Equal(SubscriptionRecordStatus.Depleted, sub.Status);

        var logs = await db.EventLogs.ToListAsync();
        Assert.Contains(logs, l => l.Action == "BOOKING_LATE_CANCELLED");
    }

    [Fact]
    public async Task X06_3_PtCancel_Ge3hAndLt3h_NoMemberLoss_RecordsViolation()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 10, usedSessions: 0, heldSessions: 2);
        var earlyBooking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(5));
        var lateBooking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(2));
        db.PtBookings.AddRange(earlyBooking, lateBooking);
        await db.SaveChangesAsync();

        var recorder = new FakePtViolationRecorder();
        var service = CreateService(db, recorder);

        // Missing reason rejected 400
        var emptyReasonEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.CancelAsync(seed.Pt1.Id, UserRole.PT, earlyBooking.Id, "   "));
        Assert.Equal(400, emptyReasonEx.StatusCode);

        var rEarly = await service.CancelAsync(seed.Pt1.Id, UserRole.PT, earlyBooking.Id, "Bận đột xuất gia đình");
        Assert.Equal(nameof(PtBookingStatus.Cancelled), rEarly.Status);
        Assert.False(rEarly.HoldSessionActive);

        var rLate = await service.CancelAsync(seed.Pt1.Id, UserRole.PT, lateBooking.Id, "Ốm đột xuất");
        Assert.Equal(nameof(PtBookingStatus.Cancelled), rLate.Status);
        Assert.False(rLate.HoldSessionActive);

        // Member loses 0 sessions
        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, sub.HeldSessions);
        Assert.Equal(0, sub.UsedSessions);

        // Violation recorder called with exact violation types
        Assert.Equal(2, recorder.Items.Count);
        Assert.Equal("CancelGe3h", recorder.Items[0].ViolationType);
        Assert.Equal(earlyBooking.Id, recorder.Items[0].BookingId);
        Assert.Equal("CancelLt3h", recorder.Items[1].ViolationType);
        Assert.Equal(lateBooking.Id, recorder.Items[1].BookingId);
    }

    [Fact]
    public async Task X06_4_Reschedule_Ge3hSucceeds_Lt3hRejected400()
    {
        await using var db = CreateDbContext();
        var targetDate = VietnamTime.Today.AddDays(3);
        var seed = await SeedAsync(db, totalSessions: 10, usedSessions: 0, heldSessions: 2);

        db.PtWeeklyAvailabilities.Add(new PtWeeklyAvailability
        {
            Id = Guid.NewGuid(),
            PtId = seed.Pt1.Id,
            DayOfWeek = (int)targetDate.DayOfWeek,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(18, 0),
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc,
            UpdatedAt = VietnamTime.NowUtc
        });

        var earlyBooking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamAt(targetDate, 8));
        var lateBooking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(2));
        db.PtBookings.AddRange(earlyBooking, lateBooking);
        await db.SaveChangesAsync();

        var service = CreateService(db);

        // Reschedule < 3h rejected 400
        var tooLateEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.RescheduleAsync(seed.Member.Id, lateBooking.Id, VietnamAt(targetDate, 14)));
        Assert.Equal(400, tooLateEx.StatusCode);

        // Reschedule >= 3h succeeds, overlaps own previous window [08:00,10:00) -> [09:00,11:00) allowed (excluding self!)
        var newStart = VietnamAt(targetDate, 9);
        var rescheduled = await service.RescheduleAsync(seed.Member.Id, earlyBooking.Id, newStart);

        Assert.Equal(nameof(PtBookingStatus.Pending), rescheduled.Status);
        Assert.Equal(newStart, rescheduled.StartAt);
        Assert.Equal(newStart.AddMinutes(120), rescheduled.EndAt);
        Assert.True(rescheduled.HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(2, sub.HeldSessions);
        Assert.Equal(0, sub.UsedSessions);
    }

    [Fact]
    public async Task X06_5_MemberNoShow_Before15mRejected_After15mConsumesAndDisputeWindow24h()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 10, usedSessions: 0, heldSessions: 3);
        var bTooEarly = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddMinutes(-10));
        var bInWindow = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddMinutes(-20));
        var bExpiredDispute = CreateBookingEntity(seed, PtBookingStatus.MemberNoShow, VietnamTime.NowUtc.AddDays(-2), holdActive: false);
        bExpiredDispute.DisputeDeadlineAt = VietnamTime.NowUtc.AddMinutes(-5);
        db.PtBookings.AddRange(bTooEarly, bInWindow, bExpiredDispute);
        await db.SaveChangesAsync();

        var service = CreateService(db);

        // Before 15m rejected 400
        var earlyEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ReportMemberNoShowAsync(seed.Pt1.Id, bTooEarly.Id, "Chưa thấy hội viên"));
        Assert.Equal(400, earlyEx.StatusCode);

        // After 15m -> MemberNoShow, consumes 1 session, sets 24h dispute deadline
        var noShow = await service.ReportMemberNoShowAsync(seed.Pt1.Id, bInWindow.Id, "Hội viên không đến sau 15 phút");
        Assert.Equal(nameof(PtBookingStatus.MemberNoShow), noShow.Status);
        Assert.False(noShow.HoldSessionActive);
        Assert.NotNull(noShow.DisputeDeadlineAt);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(2, sub.HeldSessions);
        Assert.Equal(1, sub.UsedSessions);

        // Dispute within 24h -> DisputedPendingResolution
        var disputed = await service.DisputeAsync(seed.Member.Id, bInWindow.Id, "Tôi có check-in đúng giờ");
        Assert.Equal(nameof(PtBookingStatus.DisputedPendingResolution), disputed.Status);
        Assert.Equal("Tôi có check-in đúng giờ", disputed.DisputeReason);

        // Dispute after 24h rejected 400
        var expiredEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.DisputeAsync(seed.Member.Id, bExpiredDispute.Id, "Khiếu nại muộn"));
        Assert.Equal(400, expiredEx.StatusCode);
        Assert.Equal("Đã hết thời hạn khiếu nại 24 giờ.", expiredEx.Message);
    }

    [Fact]
    public async Task X06_6_PtCompleteAndMemberConfirm_MarksSubscriptionDepletedOnLastSession()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 1, usedSessions: 0, heldSessions: 1);
        var ongoing = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddMinutes(-60));
        var ended = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(-3));
        var tooLate = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(-27));
        db.PtBookings.AddRange(ongoing, ended, tooLate);
        await db.SaveChangesAsync();

        var service = CreateService(db);

        // Before EndAt rejected 400
        var earlyEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.PtCompleteAsync(seed.Pt1.Id, ongoing.Id, "Xong sớm"));
        Assert.Equal(400, earlyEx.StatusCode);

        // Past EndAt + 24h rejected 400
        var expiredEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.PtCompleteAsync(seed.Pt1.Id, tooLate.Id, "Báo muộn"));
        Assert.Equal(400, expiredEx.StatusCode);

        // Valid window [EndAt, EndAt + 24h] -> PtCompletedPendingMember
        var ptDone = await service.PtCompleteAsync(seed.Pt1.Id, ended.Id, "Hoàn thành giáo án chân");
        Assert.Equal(nameof(PtBookingStatus.PtCompletedPendingMember), ptDone.Status);
        Assert.NotNull(ptDone.PtCompletedAt);
        Assert.NotNull(ptDone.MemberConfirmDeadlineAt);

        // Member confirms -> Completed & subscription becomes Depleted
        var confirmed = await service.MemberConfirmAsync(seed.Member.Id, ended.Id);
        Assert.Equal(nameof(PtBookingStatus.Completed), confirmed.Status);
        Assert.False(confirmed.HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, sub.HeldSessions);
        Assert.Equal(1, sub.UsedSessions);
        Assert.Equal(SubscriptionRecordStatus.Depleted, sub.Status);
    }

    [Fact]
    public async Task X06_7_AutoCompleteBookings24hJob_AutoCompletesExpiredAndConsumesHeld()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedAsync(db, totalSessions: 2, usedSessions: 1, heldSessions: 2);

        var expiredPendingConfirm = CreateBookingEntity(seed, PtBookingStatus.PtCompletedPendingMember, nowUtc.AddDays(-2));
        expiredPendingConfirm.PtCompletedAt = nowUtc.AddHours(-25);
        expiredPendingConfirm.MemberConfirmDeadlineAt = nowUtc.AddMinutes(-5);

        var stillWaiting = CreateBookingEntity(seed, PtBookingStatus.PtCompletedPendingMember, nowUtc.AddHours(-5));
        stillWaiting.PtCompletedAt = nowUtc.AddHours(-2);
        stillWaiting.MemberConfirmDeadlineAt = nowUtc.AddHours(22);

        db.PtBookings.AddRange(expiredPendingConfirm, stillWaiting);
        await db.SaveChangesAsync();

        var job = new BookingBackgroundJobs(db, new EventLogService(db));
        var count = await job.AutoCompleteBookings24hAsync();

        Assert.Equal(1, count);

        var reloaded = await db.PtBookings.ToDictionaryAsync(b => b.Id);
        Assert.Equal(PtBookingStatus.Completed, reloaded[expiredPendingConfirm.Id].Status);
        Assert.False(reloaded[expiredPendingConfirm.Id].HoldSessionActive);
        Assert.Equal(PtBookingStatus.PtCompletedPendingMember, reloaded[stillWaiting.Id].Status);
        Assert.True(reloaded[stillWaiting.Id].HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(1, sub.HeldSessions);
        Assert.Equal(2, sub.UsedSessions);
        Assert.Equal(SubscriptionRecordStatus.Depleted, sub.Status);
    }

    [Fact]
    public async Task X06_8_PtNoShowAndDisputedMemberNoShow_AdminResolveWithoutDoubleRefundOrDoubleConsume()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 1, usedSessions: 0, heldSessions: 2);
        var recorder = new FakePtViolationRecorder();
        var service = CreateService(db, recorder);

        // Case A: Member reports PT no-show after 15m -> Admin refunds & records PtNoShow violation
        var ptNoShowBooking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddMinutes(-30));
        // Case B: Member no-show on last session (marks Depleted) -> Member disputes -> Admin refunds cleanly
        var memberNoShowBooking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(-2));
        db.PtBookings.AddRange(ptNoShowBooking, memberNoShowBooking);
        await db.SaveChangesAsync();

        var reported = await service.ReportPtNoShowAsync(seed.Member.Id, ptNoShowBooking.Id, "PT không xuất hiện sau 20 phút");
        Assert.Equal(nameof(PtBookingStatus.PtNoShowPendingResolution), reported.Status);
        Assert.True(reported.HoldSessionActive);

        // Listed in Admin disputes queue
        var disputes = await service.ListDisputedBookingsAsync();
        Assert.Single(disputes);
        Assert.Equal(ptNoShowBooking.Id, disputes[0].Id);

        var resolvedPtNoShow = await service.AdminResolveAsync(
            seed.Admin.Id,
            ptNoShowBooking.Id,
            new AdminResolveBookingRequest("RefundMember", RecordPtNoShowViolation: true, "Xác minh camera PT vắng mặt"));

        Assert.Equal(nameof(PtBookingStatus.Cancelled), resolvedPtNoShow.Status);
        Assert.False(resolvedPtNoShow.HoldSessionActive);
        Assert.Equal("Xác minh camera PT vắng mặt", resolvedPtNoShow.AdminResolutionNote);
        Assert.Single(recorder.Items);
        Assert.Equal("PtNoShow", recorder.Items[0].ViolationType);
        Assert.Equal(ptNoShowBooking.Id, recorder.Items[0].BookingId);

        var subAfterA = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(1, subAfterA.HeldSessions);
        Assert.Equal(0, subAfterA.UsedSessions);

        // Case B: PT reports member no-show -> consumes last session -> Depleted
        await service.ReportMemberNoShowAsync(seed.Pt1.Id, memberNoShowBooking.Id, "HV vắng mặt");
        var subAfterNoShow = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, subAfterNoShow.HeldSessions);
        Assert.Equal(1, subAfterNoShow.UsedSessions);
        Assert.Equal(SubscriptionRecordStatus.Depleted, subAfterNoShow.Status);

        // Member disputes within 24h
        await service.DisputeAsync(seed.Member.Id, memberNoShowBooking.Id, "Hôm đó tôi có đến phòng tập");

        // Admin refunds -> decrements UsedSessions safely & reverts Depleted -> Active (no double-refund)
        var resolvedMemberNoShow = await service.AdminResolveAsync(
            seed.Admin.Id,
            memberNoShowBooking.Id,
            new AdminResolveBookingRequest("RefundMember", RecordPtNoShowViolation: false, "Hoàn buổi cho hội viên"));

        Assert.Equal(nameof(PtBookingStatus.Cancelled), resolvedMemberNoShow.Status);
        var subAfterB = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, subAfterB.HeldSessions);
        Assert.Equal(0, subAfterB.UsedSessions);
        Assert.Equal(SubscriptionRecordStatus.Active, subAfterB.Status);
    }

    [Fact]
    public async Task AdminResolve_CompleteSessionFromDisputedMemberNoShow_DoesNotDoubleConsume()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 5, usedSessions: 0, heldSessions: 1);
        var booking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddMinutes(-45));
        db.PtBookings.Add(booking);
        await db.SaveChangesAsync();

        var service = CreateService(db);
        await service.ReportMemberNoShowAsync(seed.Pt1.Id, booking.Id, "HV không đến");
        await service.DisputeAsync(seed.Member.Id, booking.Id, "Tôi bị nhầm giờ");

        var resolved = await service.AdminResolveAsync(
            seed.Admin.Id,
            booking.Id,
            new AdminResolveBookingRequest("CompleteSession", RecordPtNoShowViolation: false, "Giữ kết quả trừ buổi"));

        Assert.Equal(nameof(PtBookingStatus.Completed), resolved.Status);
        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(0, sub.HeldSessions);
        Assert.Equal(1, sub.UsedSessions);
    }

    [Fact]
    public async Task DiContainer_ResolvesRegisteredViolationRecorder_EvenWithOptionalParameter()
    {
        await using var db = CreateDbContext();
        var seed = await SeedAsync(db, totalSessions: 5, usedSessions: 0, heldSessions: 1);
        var booking = CreateBookingEntity(seed, PtBookingStatus.Approved, VietnamTime.NowUtc.AddHours(5));
        db.PtBookings.Add(booking);
        await db.SaveChangesAsync();

        var fakeRecorder = new FakePtViolationRecorder();
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddScoped<ISubscriptionGateService, DatabaseSubscriptionGateService>();
        services.AddScoped<IEventLogService, EventLogService>();
        services.AddSingleton<IPtViolationRecorder>(fakeRecorder);
        services.AddScoped<IPtBookingService, PtBookingService>();

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IPtBookingService>();

        await svc.CancelAsync(seed.Pt1.Id, UserRole.PT, booking.Id, "Lý do cá nhân");
        Assert.Single(fakeRecorder.Items);
        Assert.Equal("CancelGe3h", fakeRecorder.Items[0].ViolationType);
    }
}

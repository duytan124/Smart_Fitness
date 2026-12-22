using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class PtBookingAvailabilityTests
{
    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"pt_booking_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static DateTimeOffset VietnamAt(DateOnly date, int hour, int minute = 0)
    {
        var dt = date.ToDateTime(new TimeOnly(hour, minute));
        var offset = VietnamTime.TimeZone.GetUtcOffset(dt);
        return new DateTimeOffset(dt, offset).ToUniversalTime();
    }

    private sealed record SeedContext(
        User Member,
        User Pt1,
        User Pt2,
        User Staff,
        User Admin,
        Subscription HvSubscription,
        Subscription PtSubscription);

    private static async Task<SeedContext> SeedBaseAsync(
        SmartFitnessDbContext db,
        int totalSessions = 10,
        decimal pt1SessionRate = 350_000m,
        DateOnly? availabilityDate = null)
    {
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "member-m4@test.local",
            FullName = "Nguyễn Hội Viên",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt1 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt1-m4@test.local",
            FullName = "Trần Huấn Luyện",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pt2 = new User
        {
            Id = Guid.NewGuid(),
            Email = "pt2-m4@test.local",
            FullName = "Lê Huấn Luyện",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var staff = new User
        {
            Id = Guid.NewGuid(),
            Email = "staff-m4@test.local",
            FullName = "Phạm Lễ Tân",
            PasswordHash = "hash",
            Role = UserRole.Staff,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Email = "admin-m4@test.local",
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
            SessionRateVnd = pt1SessionRate,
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
            SessionRateVnd = 250_000m,
            CommissionPercent = 10m,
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
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddMonths(6),
            DurationMonthsSnapshot = 6,
            FreezeUsed = false,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var ptSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = nowUtc.AddDays(-5),
            EndAt = nowUtc.AddDays(60),
            TotalSessions = totalSessions,
            UsedSessions = 0,
            HeldSessions = 0,
            AssignedPtId = pt1.Id,
            SellerPtId = pt1.Id,
            CommissionRateSnapshot = 12m,
            DurationMonthsSnapshot = 2,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(member, pt1, pt2, staff, admin);
        db.PtProfiles.AddRange(pt1Profile, pt2Profile);
        db.Subscriptions.AddRange(hvSub, ptSub);

        if (availabilityDate.HasValue)
        {
            db.PtWeeklyAvailabilities.Add(new PtWeeklyAvailability
            {
                Id = Guid.NewGuid(),
                PtId = pt1.Id,
                DayOfWeek = (int)availabilityDate.Value.DayOfWeek,
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(18, 0),
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            });
        }

        await db.SaveChangesAsync();
        return new SeedContext(member, pt1, pt2, staff, admin, hvSub, ptSub);
    }

    [Fact]
    public void BookingSlotRules_HalfOpenOverlap_AndFixed120Minutes()
    {
        var day = VietnamTime.Today.AddDays(2);
        var s8 = VietnamAt(day, 8);
        var s9 = VietnamAt(day, 9);
        var s10 = VietnamAt(day, 10);
        var s11 = VietnamAt(day, 11);
        var s12 = VietnamAt(day, 12);

        // BR-15: fixed 120 minutes
        Assert.Equal(s10, BookingSlotRules.ComputeEndAt(s8));
        Assert.Equal(120, BookingSlotRules.FixedSessionMinutes);

        // BR-16: adjacent [08:00, 10:00) and [10:00, 12:00) do NOT overlap
        Assert.False(BookingSlotRules.Overlaps(s8, s10, s10, s12));
        Assert.False(BookingSlotRules.Overlaps(s10, s12, s8, s10));

        // Overlapping [08:00, 10:00) and [09:00, 11:00) DO overlap
        Assert.True(BookingSlotRules.Overlaps(s8, s10, s9, s11));
        Assert.True(BookingSlotRules.Overlaps(s9, s11, s8, s10));
    }

    [Fact]
    public async Task CreateBooking_ValidAndAdjacentSucceed_OverlapRejected409()
    {
        await using var db = CreateDbContext();
        var targetDate = VietnamTime.Today.AddDays(3);
        var seed = await SeedBaseAsync(db, totalSessions: 10, pt1SessionRate: 420_000m, availabilityDate: targetDate);

        var eventLog = new EventLogService(db);
        var gate = new DatabaseSubscriptionGateService(db);
        var bookingService = new PtBookingService(db, gate, eventLog);

        // Booking 1: [08:00, 10:00)
        var start1 = VietnamAt(targetDate, 8);
        var b1 = await bookingService.CreateBookingAsync(
            seed.Member.Id,
            new CreateBookingRequest(seed.Pt1.Id, start1));

        Assert.Equal(nameof(PtBookingStatus.Pending), b1.Status);
        Assert.Equal(start1, b1.StartAt);
        Assert.Equal(start1.AddMinutes(120), b1.EndAt);
        Assert.Equal(420_000m, b1.SessionRateSnapshotVnd);
        Assert.True(b1.HoldSessionActive);

        // Adjacent Booking 2: [10:00, 12:00) — must succeed!
        var start2 = VietnamAt(targetDate, 10);
        var b2 = await bookingService.CreateBookingAsync(
            seed.Member.Id,
            new CreateBookingRequest(seed.Pt1.Id, start2));

        Assert.Equal(nameof(PtBookingStatus.Pending), b2.Status);
        Assert.Equal(start2.AddMinutes(120), b2.EndAt);

        var updatedSub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(2, updatedSub.HeldSessions);
        Assert.Equal(0, updatedSub.UsedSessions);

        // Overlapping Booking 3: [09:00, 11:00) — must throw 409!
        var overlapEx = await Assert.ThrowsAsync<DomainException>(() =>
            bookingService.CreateBookingAsync(
                seed.Member.Id,
                new CreateBookingRequest(seed.Pt1.Id, VietnamAt(targetDate, 9))));
        Assert.Equal(409, overlapEx.StatusCode);

        var histories = await db.BookingStatusHistories.ToListAsync();
        Assert.Equal(2, histories.Count);
        Assert.All(histories, h => Assert.Equal(PtBookingStatus.Pending, h.ToStatus));
    }

    [Fact]
    public async Task CreateBooking_OutsideAvailabilityOrBlockedSlotOrTooSoon_Rejected()
    {
        await using var db = CreateDbContext();
        var targetDate = VietnamTime.Today.AddDays(3);
        var seed = await SeedBaseAsync(db, availabilityDate: targetDate);

        db.PtBlockedSlots.Add(new PtBlockedSlot
        {
            Id = Guid.NewGuid(),
            PtId = seed.Pt1.Id,
            StartAt = VietnamAt(targetDate, 14),
            EndAt = VietnamAt(targetDate, 16),
            Reason = "Họp nội bộ",
            CreatedAt = VietnamTime.NowUtc
        });
        await db.SaveChangesAsync();

        var bookingService = new PtBookingService(
            db,
            new DatabaseSubscriptionGateService(db),
            new EventLogService(db));

        // Outside weekly availability [17:00, 19:00) exceeds 18:00
        var outsideEx = await Assert.ThrowsAsync<DomainException>(() =>
            bookingService.CreateBookingAsync(
                seed.Member.Id,
                new CreateBookingRequest(seed.Pt1.Id, VietnamAt(targetDate, 17))));
        Assert.Equal(400, outsideEx.StatusCode);
        Assert.Equal("BOOKING_OUTSIDE_AVAILABILITY", outsideEx.Code);

        // Overlapping blocked slot [13:00, 15:00) overlaps [14:00, 16:00)
        var blockedEx = await Assert.ThrowsAsync<DomainException>(() =>
            bookingService.CreateBookingAsync(
                seed.Member.Id,
                new CreateBookingRequest(seed.Pt1.Id, VietnamAt(targetDate, 13))));
        Assert.Equal(409, blockedEx.StatusCode);
        Assert.Equal("BOOKING_SLOT_BLOCKED", blockedEx.Code);

        // Booking within 1h of start
        var tooSoonEx = await Assert.ThrowsAsync<DomainException>(() =>
            bookingService.CreateBookingAsync(
                seed.Member.Id,
                new CreateBookingRequest(seed.Pt1.Id, VietnamTime.NowUtc.AddMinutes(30))));
        Assert.Equal(400, tooSoonEx.StatusCode);
        Assert.Equal("BOOKING_TOO_SOON", tooSoonEx.Code);
    }

    [Fact]
    public async Task ApproveKeepsHeldSession_RejectRefundsHeldSession_AndEnforcesOwnership()
    {
        await using var db = CreateDbContext();
        var targetDate = VietnamTime.Today.AddDays(3);
        var seed = await SeedBaseAsync(db, availabilityDate: targetDate);
        var bookingService = new PtBookingService(
            db,
            new DatabaseSubscriptionGateService(db),
            new EventLogService(db));

        var b1 = await bookingService.CreateBookingAsync(
            seed.Member.Id,
            new CreateBookingRequest(seed.Pt1.Id, VietnamAt(targetDate, 8)));
        var b2 = await bookingService.CreateBookingAsync(
            seed.Member.Id,
            new CreateBookingRequest(seed.Pt1.Id, VietnamAt(targetDate, 10)));

        // Non-owning PT cannot approve
        var notOwnerEx = await Assert.ThrowsAsync<DomainException>(() =>
            bookingService.ApproveBookingAsync(seed.Pt2.Id, b1.Id));
        Assert.Equal(403, notOwnerEx.StatusCode);

        // Approve keeps HeldSessions
        var approved = await bookingService.ApproveBookingAsync(seed.Pt1.Id, b1.Id);
        Assert.Equal(nameof(PtBookingStatus.Approved), approved.Status);
        Assert.True(approved.HoldSessionActive);
        var subAfterApprove = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(2, subAfterApprove.HeldSessions);

        // Reject refunds HeldSessions
        var rejected = await bookingService.RejectBookingAsync(seed.Pt1.Id, b2.Id, "Bận đột xuất");
        Assert.Equal(nameof(PtBookingStatus.Rejected), rejected.Status);
        Assert.False(rejected.HoldSessionActive);
        Assert.Equal("Bận đột xuất", rejected.CancelReason);
        var subAfterReject = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(1, subAfterReject.HeldSessions);
        Assert.Equal(0, subAfterReject.UsedSessions);
    }

    [Fact]
    public async Task ExpireUnapprovedBookingsJob_ExpiresNearStartAndOldPending_RefundsHeld()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedBaseAsync(db, totalSessions: 10);

        // 1. Starts in 45 min (< 1h cutoff) -> must expire
        var bNearStart = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = nowUtc.AddMinutes(45),
            EndAt = nowUtc.AddMinutes(165),
            Status = PtBookingStatus.Pending,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc.AddHours(-2),
            UpdatedAt = nowUtc.AddHours(-2)
        };

        // 2. Created 25 hours ago (>= 24h cutoff) even though start is 3 days away -> must expire
        var bOldCreated = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = nowUtc.AddDays(3),
            EndAt = nowUtc.AddDays(3).AddMinutes(120),
            Status = PtBookingStatus.Pending,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc.AddHours(-25),
            UpdatedAt = nowUtc.AddHours(-25)
        };

        // 3. Fresh booking starting in 2 days -> must remain Pending
        var bFresh = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = nowUtc.AddDays(2),
            EndAt = nowUtc.AddDays(2).AddMinutes(120),
            Status = PtBookingStatus.Pending,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc.AddHours(-1),
            UpdatedAt = nowUtc.AddHours(-1)
        };

        seed.PtSubscription.HeldSessions = 3;
        db.PtBookings.AddRange(bNearStart, bOldCreated, bFresh);
        await db.SaveChangesAsync();

        var job = new BookingBackgroundJobs(db, new EventLogService(db));
        var expiredCount = await job.ExpireUnapprovedBookingsAsync();

        Assert.Equal(2, expiredCount);

        var reloaded = await db.PtBookings.ToDictionaryAsync(b => b.Id);
        Assert.Equal(PtBookingStatus.ExpiredApproval, reloaded[bNearStart.Id].Status);
        Assert.False(reloaded[bNearStart.Id].HoldSessionActive);
        Assert.Equal(PtBookingStatus.ExpiredApproval, reloaded[bOldCreated.Id].Status);
        Assert.False(reloaded[bOldCreated.Id].HoldSessionActive);
        Assert.Equal(PtBookingStatus.Pending, reloaded[bFresh.Id].Status);
        Assert.True(reloaded[bFresh.Id].HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(1, sub.HeldSessions);
        Assert.Equal(0, sub.UsedSessions);
    }

    [Fact]
    public async Task X01_MemberLockHook_CancelsFuturePendingAndApproved_RefundsHeld_KeepsUsedZero()
    {
        await using var db = CreateDbContext();
        var nowUtc = VietnamTime.NowUtc;
        var seed = await SeedBaseAsync(db, totalSessions: 10);

        var futurePending = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = nowUtc.AddDays(2),
            EndAt = nowUtc.AddDays(2).AddMinutes(120),
            Status = PtBookingStatus.Pending,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var futureApproved = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = nowUtc.AddDays(4),
            EndAt = nowUtc.AddDays(4).AddMinutes(120),
            Status = PtBookingStatus.Approved,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var pastApproved = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = seed.Member.Id,
            PtId = seed.Pt1.Id,
            SubscriptionId = seed.PtSubscription.Id,
            StartAt = nowUtc.AddDays(-2),
            EndAt = nowUtc.AddDays(-2).AddMinutes(120),
            Status = PtBookingStatus.Approved,
            SessionRateSnapshotVnd = 350_000m,
            HoldSessionActive = true,
            CreatedAt = nowUtc.AddDays(-3),
            UpdatedAt = nowUtc.AddDays(-3)
        };

        seed.PtSubscription.HeldSessions = 3;
        db.PtBookings.AddRange(futurePending, futureApproved, pastApproved);
        await db.SaveChangesAsync();

        var eventLog = new EventLogService(db);
        var lockCache = new UserLockCache(
            db,
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<UserLockCache>.Instance,
            redis: null);
        var hook = new PtBookingMemberLockHook(db, eventLog);
        var memberAccountService = new MemberAccountService(db, lockCache, eventLog, [hook]);

        await memberAccountService.LockAsync(seed.Member.Id, "Vi phạm quy chế", seed.Admin.Id, "127.0.0.1");

        var reloaded = await db.PtBookings.ToDictionaryAsync(b => b.Id);
        Assert.Equal(PtBookingStatus.Cancelled, reloaded[futurePending.Id].Status);
        Assert.False(reloaded[futurePending.Id].HoldSessionActive);
        Assert.Equal("Tài khoản hội viên bị khóa", reloaded[futurePending.Id].CancelReason);

        Assert.Equal(PtBookingStatus.Cancelled, reloaded[futureApproved.Id].Status);
        Assert.False(reloaded[futureApproved.Id].HoldSessionActive);
        Assert.Equal("Tài khoản hội viên bị khóa", reloaded[futureApproved.Id].CancelReason);

        // Past booking is NOT touched by lock hook
        Assert.Equal(PtBookingStatus.Approved, reloaded[pastApproved.Id].Status);
        Assert.True(reloaded[pastApproved.Id].HoldSessionActive);

        var sub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
        Assert.Equal(1, sub.HeldSessions);
        Assert.Equal(0, sub.UsedSessions);

        var histories = await db.BookingStatusHistories.ToListAsync();
        Assert.Equal(2, histories.Count);
        Assert.All(histories, h => Assert.Equal(PtBookingStatus.Cancelled, h.ToStatus));
    }

    [Fact]
    public async Task X02_FreezeHook_CancelsPendingInWindow_AndBlocksApprovedWith409()
    {
        // Case 1: Only Pending in window -> cancels Pending in window, leaves outside Pending alone, freezes HV sub
        await using (var db = CreateDbContext())
        {
            var freezeStart = VietnamTime.Today.AddDays(2);
            var freezeEnd = VietnamTime.Today.AddDays(5);
            var seed = await SeedBaseAsync(db, totalSessions: 10);

            var pendingInside = new PtBooking
            {
                Id = Guid.NewGuid(),
                MemberId = seed.Member.Id,
                PtId = seed.Pt1.Id,
                SubscriptionId = seed.PtSubscription.Id,
                StartAt = VietnamAt(freezeStart, 9),
                EndAt = VietnamAt(freezeStart, 11),
                Status = PtBookingStatus.Pending,
                SessionRateSnapshotVnd = 350_000m,
                HoldSessionActive = true,
                CreatedAt = VietnamTime.NowUtc,
                UpdatedAt = VietnamTime.NowUtc
            };
            var pendingOutside = new PtBooking
            {
                Id = Guid.NewGuid(),
                MemberId = seed.Member.Id,
                PtId = seed.Pt1.Id,
                SubscriptionId = seed.PtSubscription.Id,
                StartAt = VietnamAt(freezeEnd.AddDays(1), 8),
                EndAt = VietnamAt(freezeEnd.AddDays(1), 10),
                Status = PtBookingStatus.Pending,
                SessionRateSnapshotVnd = 350_000m,
                HoldSessionActive = true,
                CreatedAt = VietnamTime.NowUtc,
                UpdatedAt = VietnamTime.NowUtc
            };

            seed.PtSubscription.HeldSessions = 2;
            db.PtBookings.AddRange(pendingInside, pendingOutside);
            await db.SaveChangesAsync();

            var eventLog = new EventLogService(db);
            var freezeHook = new PtBookingFreezeHook(db, eventLog);
            var actionService = new SubscriptionActionService(db, eventLog, [freezeHook], []);

            var result = await actionService.FreezeSubscriptionAsync(
                seed.HvSubscription.Id,
                seed.Staff.Id,
                new FreezeSubscriptionRequest(freezeStart, freezeEnd, "Đi công tác"));

            Assert.Equal(nameof(SubscriptionRecordStatus.Frozen), result.Subscription.Status);

            var reloaded = await db.PtBookings.ToDictionaryAsync(b => b.Id);
            Assert.Equal(PtBookingStatus.Cancelled, reloaded[pendingInside.Id].Status);
            Assert.False(reloaded[pendingInside.Id].HoldSessionActive);
            Assert.Equal(PtBookingStatus.Pending, reloaded[pendingOutside.Id].Status);
            Assert.True(reloaded[pendingOutside.Id].HoldSessionActive);

            var ptSub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
            Assert.Equal(1, ptSub.HeldSessions);
        }

        // Case 2: Approved booking inside window -> throws 409 and does NOT cancel sibling Pending!
        await using (var db = CreateDbContext())
        {
            var freezeStart = VietnamTime.Today.AddDays(2);
            var freezeEnd = VietnamTime.Today.AddDays(5);
            var seed = await SeedBaseAsync(db, totalSessions: 10);

            var pendingInside = new PtBooking
            {
                Id = Guid.NewGuid(),
                MemberId = seed.Member.Id,
                PtId = seed.Pt1.Id,
                SubscriptionId = seed.PtSubscription.Id,
                StartAt = VietnamAt(freezeStart, 9),
                EndAt = VietnamAt(freezeStart, 11),
                Status = PtBookingStatus.Pending,
                SessionRateSnapshotVnd = 350_000m,
                HoldSessionActive = true,
                CreatedAt = VietnamTime.NowUtc,
                UpdatedAt = VietnamTime.NowUtc
            };
            var approvedInside = new PtBooking
            {
                Id = Guid.NewGuid(),
                MemberId = seed.Member.Id,
                PtId = seed.Pt1.Id,
                SubscriptionId = seed.PtSubscription.Id,
                StartAt = VietnamAt(freezeEnd, 14),
                EndAt = VietnamAt(freezeEnd, 16),
                Status = PtBookingStatus.Approved,
                SessionRateSnapshotVnd = 350_000m,
                HoldSessionActive = true,
                CreatedAt = VietnamTime.NowUtc,
                UpdatedAt = VietnamTime.NowUtc
            };

            seed.PtSubscription.HeldSessions = 2;
            db.PtBookings.AddRange(pendingInside, approvedInside);
            await db.SaveChangesAsync();

            var eventLog = new EventLogService(db);
            var freezeHook = new PtBookingFreezeHook(db, eventLog);
            var actionService = new SubscriptionActionService(db, eventLog, [freezeHook], []);

            var ex = await Assert.ThrowsAsync<DomainException>(() =>
                actionService.FreezeSubscriptionAsync(
                    seed.HvSubscription.Id,
                    seed.Staff.Id,
                    new FreezeSubscriptionRequest(freezeStart, freezeEnd, "Đi công tác")));

            Assert.Equal(409, ex.StatusCode);
            Assert.Equal("FREEZE_BLOCKED_BY_APPROVED_BOOKINGS", ex.Code);

            var reloaded = await db.PtBookings.ToDictionaryAsync(b => b.Id);
            Assert.Equal(PtBookingStatus.Pending, reloaded[pendingInside.Id].Status);
            Assert.Equal(PtBookingStatus.Approved, reloaded[approvedInside.Id].Status);
            var ptSub = await db.Subscriptions.FirstAsync(s => s.Id == seed.PtSubscription.Id);
            Assert.Equal(2, ptSub.HeldSessions);
            var hvSub = await db.Subscriptions.FirstAsync(s => s.Id == seed.HvSubscription.Id);
            Assert.Equal(SubscriptionRecordStatus.Active, hvSub.Status);
        }
    }

    [Fact]
    public async Task AvailabilityService_ValidatesOverlap_AndGeneratesFreeSlotsRespectingBlockAndBookings()
    {
        await using var db = CreateDbContext();
        var targetDate = VietnamTime.Today.AddDays(3);
        var seed = await SeedBaseAsync(db);

        var service = new PtAvailabilityService(db, new EventLogService(db));

        // Overlapping weekly windows rejected with 400
        var overlapEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ReplaceWeeklyAvailabilityAsync(
                seed.Pt1.Id,
                new ReplaceWeeklyAvailabilityRequest(
                [
                    new PtWeeklyAvailabilityItemRequest((int)targetDate.DayOfWeek, new TimeOnly(8, 0), new TimeOnly(12, 0)),
                    new PtWeeklyAvailabilityItemRequest((int)targetDate.DayOfWeek, new TimeOnly(11, 0), new TimeOnly(14, 0))
                ]),
                seed.Pt1.Id,
                nameof(UserRole.PT)));
        Assert.Equal(400, overlapEx.StatusCode);

        // Save valid window 08:00-14:00 (step 60 -> starts 08, 09, 10, 11, 12)
        var saved = await service.ReplaceWeeklyAvailabilityAsync(
            seed.Pt1.Id,
            new ReplaceWeeklyAvailabilityRequest(
            [
                new PtWeeklyAvailabilityItemRequest((int)targetDate.DayOfWeek, new TimeOnly(8, 0), new TimeOnly(14, 0))
            ]),
            seed.Pt1.Id,
            nameof(UserRole.PT));
        Assert.Single(saved);

        // Block [10:00, 12:00) -> eliminates 09:00-11:00, 10:00-12:00, 11:00-13:00; leaves 08:00-10:00 and 12:00-14:00!
        await service.AddBlockedSlotAsync(
            seed.Pt1.Id,
            new CreateBlockedSlotRequest(VietnamAt(targetDate, 10), VietnamAt(targetDate, 12), "Nghỉ trưa"),
            seed.Pt1.Id,
            nameof(UserRole.PT));

        var free = await service.GetFreeSlotsAsync(seed.Pt1.Id, targetDate, targetDate);
        Assert.Equal(120, free.FixedSessionMinutes);
        Assert.Equal(2, free.Slots.Count);
        Assert.Equal("08:00", free.Slots[0].LocalStartTime);
        Assert.Equal("10:00", free.Slots[0].LocalEndTime);
        Assert.Equal("12:00", free.Slots[1].LocalStartTime);
        Assert.Equal("14:00", free.Slots[1].LocalEndTime);

        // Range > 14 days rejected
        var rangeEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.GetFreeSlotsAsync(seed.Pt1.Id, targetDate, targetDate.AddDays(14)));
        Assert.Equal(400, rangeEx.StatusCode);
    }
}

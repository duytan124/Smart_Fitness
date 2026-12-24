using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class NotificationAndCronTests
{
    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class RecordingNotificationRealtimeNotifier : INotificationRealtimeNotifier
    {
        public List<(Guid UserId, NotificationDto Dto, int UnreadCount)> Received { get; } = [];
        public List<(Guid UserId, int UnreadCount)> UnreadChanges { get; } = [];

        public Task NotifyReceivedAsync(
            Guid userId,
            NotificationDto dto,
            int unreadCount,
            CancellationToken ct = default)
        {
            Received.Add((userId, dto, unreadCount));
            return Task.CompletedTask;
        }

        public Task NotifyUnreadCountChangedAsync(
            Guid userId,
            int unreadCount,
            CancellationToken ct = default)
        {
            UnreadChanges.Add((userId, unreadCount));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWebPushClient(string? vapidPublicKey = null) : IWebPushClient
    {
        public string? VapidPublicKey { get; } = vapidPublicKey;
        public List<(Guid SubscriptionId, Guid UserId, string Title, string Body, string? DeepLink)> Sent { get; } = [];
        public bool ShouldThrow { get; set; }

        public Task SendAsync(
            PushSubscriptionRecord sub,
            string title,
            string body,
            string? deepLink,
            CancellationToken ct = default)
        {
            if (ShouldThrow)
            {
                throw new InvalidOperationException("Simulated push failure");
            }

            Sent.Add((sub.Id, sub.UserId, title, body, deepLink));
            return Task.CompletedTask;
        }
    }

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"m8_notifications_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static User CreateUser(UserRole role, DateTimeOffset nowUtc, string fullName) =>
        new()
        {
            Id = Guid.NewGuid(),
            Email = $"{role.ToString().ToLowerInvariant()}_{Guid.NewGuid():N}@test.local",
            FullName = fullName,
            PasswordHash = "hash",
            Role = role,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

    private static (NotificationService Service, MaintenanceBackgroundJobs Jobs, RecordingNotificationRealtimeNotifier Realtime, FakeWebPushClient Push)
        CreateSut(SmartFitnessDbContext db, FakeTimeProvider clock, bool pushShouldThrow = false)
    {
        var eventLogService = new EventLogService(db);
        var realtime = new RecordingNotificationRealtimeNotifier();
        var push = new FakeWebPushClient("BTestPublicKey123") { ShouldThrow = pushShouldThrow };
        var notificationService = new NotificationService(
            db,
            realtime,
            push,
            eventLogService,
            NullLogger<NotificationService>.Instance,
            clock);
        var jobs = new MaintenanceBackgroundJobs(db, notificationService, eventLogService, clock);
        return (notificationService, jobs, realtime, push);
    }

    [Fact]
    public async Task CreateAndDispatchAsync_WithSameDedupeKey_StoresSingleRowAndDispatchesOnce()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();
        var member = CreateUser(UserRole.Member, baseTime, "Nguyễn Minh");
        db.Users.Add(member);
        await db.SaveChangesAsync();

        var (service, _, realtime, push) = CreateSut(db, clock);
        await service.SavePushSubscriptionAsync(
            member.Id,
            new SavePushSubscriptionRequest("https://push.example.com/sub/1", "p256dh-secret", "auth-secret", "Chrome"));

        var first = await service.CreateAndDispatchAsync(
            member.Id,
            NotificationType.System,
            "Chào mừng",
            "Chào mừng bạn đến Smart Fitness",
            "/member",
            "welcome:1");

        var second = await service.CreateAndDispatchAsync(
            member.Id,
            NotificationType.System,
            "Chào mừng lần 2",
            "Không được phép trùng lặp",
            "/member",
            "welcome:1");

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.Equal(baseTime.AddDays(90), first!.ExpiresAt);
        Assert.Equal(1, await db.Notifications.CountAsync());
        Assert.Single(realtime.Received);
        Assert.Equal(1, realtime.Received[0].UnreadCount);
        Assert.Single(push.Sent);

        // Xác nhận event_logs không lưu endpoint/p256dh/auth nhạy cảm.
        var logs = await db.EventLogs.ToListAsync();
        Assert.All(logs, log =>
        {
            Assert.DoesNotContain("https://push.example.com/sub/1", log.MetadataJson);
            Assert.DoesNotContain("p256dh-secret", log.MetadataJson);
            Assert.DoesNotContain("auth-secret", log.MetadataJson);
        });
    }

    [Fact]
    public async Task CreateAndDispatchAsync_PushFailureDoesNotBreakPersistence()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();
        var member = CreateUser(UserRole.Member, baseTime, "Trần Hoa");
        db.Users.Add(member);
        await db.SaveChangesAsync();

        var (service, _, realtime, _) = CreateSut(db, clock, pushShouldThrow: true);
        await service.SavePushSubscriptionAsync(
            member.Id,
            new SavePushSubscriptionRequest("https://push.example.com/sub/err", "p256dh", "auth"));

        var created = await service.CreateAndDispatchAsync(
            member.Id,
            NotificationType.BookingUpdate,
            "Cập nhật lịch",
            "Lịch đã được duyệt",
            "/member/bookings");

        Assert.NotNull(created);
        Assert.Equal(1, await db.Notifications.CountAsync());
        Assert.Single(realtime.Received);
    }

    [Fact]
    public async Task SendPtRemindersAsync_NotifiesBothMemberAndPtForWindow60To120OnlyAndIsIdempotent()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 2, 0, 0, TimeSpan.Zero); // 09:00 ICT
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var member = CreateUser(UserRole.Member, baseTime, "Hội Viên A");
        var pt = CreateUser(UserRole.PT, baseTime, "Huấn Luyện Viên B");
        db.Users.AddRange(member, pt);

        var sub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-10),
            EndAt = baseTime.AddDays(20),
            TotalSessions = 10,
            UsedSessions = 2,
            AssignedPtId = pt.Id,
            CreatedAt = baseTime.AddDays(-10),
            UpdatedAt = baseTime.AddDays(-10)
        };
        db.Subscriptions.Add(sub);

        var inWindowBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = pt.Id,
            SubscriptionId = sub.Id,
            StartAt = baseTime.AddMinutes(90),
            EndAt = baseTime.AddMinutes(150),
            Status = PtBookingStatus.Approved,
            CreatedAt = baseTime.AddDays(-1),
            UpdatedAt = baseTime.AddDays(-1)
        };
        var tooSoonBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = pt.Id,
            SubscriptionId = sub.Id,
            StartAt = baseTime.AddMinutes(30),
            EndAt = baseTime.AddMinutes(90),
            Status = PtBookingStatus.Approved,
            CreatedAt = baseTime.AddDays(-1),
            UpdatedAt = baseTime.AddDays(-1)
        };
        var tooFarBooking = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = pt.Id,
            SubscriptionId = sub.Id,
            StartAt = baseTime.AddMinutes(180),
            EndAt = baseTime.AddMinutes(240),
            Status = PtBookingStatus.Approved,
            CreatedAt = baseTime.AddDays(-1),
            UpdatedAt = baseTime.AddDays(-1)
        };
        var pendingInWindow = new PtBooking
        {
            Id = Guid.NewGuid(),
            MemberId = member.Id,
            PtId = pt.Id,
            SubscriptionId = sub.Id,
            StartAt = baseTime.AddMinutes(95),
            EndAt = baseTime.AddMinutes(155),
            Status = PtBookingStatus.Pending,
            CreatedAt = baseTime.AddDays(-1),
            UpdatedAt = baseTime.AddDays(-1)
        };
        db.PtBookings.AddRange(inWindowBooking, tooSoonBooking, tooFarBooking, pendingInWindow);
        await db.SaveChangesAsync();

        var (_, jobs, _, _) = CreateSut(db, clock);

        var firstRun = await jobs.SendPtRemindersAsync();
        var secondRun = await jobs.SendPtRemindersAsync();

        Assert.Equal(2, firstRun);
        Assert.Equal(0, secondRun);

        var notifications = await db.Notifications.ToListAsync();
        Assert.Equal(2, notifications.Count);

        var memberNotif = Assert.Single(notifications, n => n.UserId == member.Id);
        var ptNotif = Assert.Single(notifications, n => n.UserId == pt.Id);
        Assert.Equal(NotificationType.PtReminder, memberNotif.Type);
        Assert.Equal("/member/bookings", memberNotif.DeepLink);
        Assert.Equal($"pt-reminder:{inWindowBooking.Id}:{member.Id}", memberNotif.DedupeKey);
        Assert.Equal("/pt/schedule", ptNotif.DeepLink);
        Assert.Equal($"pt-reminder:{inWindowBooking.Id}:{pt.Id}", ptNotif.DedupeKey);
    }

    [Fact]
    public async Task SendExpiringSubscriptionRemindersAsync_Reminds3To5DaysOnlyAndIsIdempotentPerDay()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 1, 0, 0, TimeSpan.Zero); // 08:00 ICT
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var m4 = CreateUser(UserRole.Member, baseTime, "HV 4d");
        var m1 = CreateUser(UserRole.Member, baseTime, "HV 1d");
        var m10 = CreateUser(UserRole.Member, baseTime, "HV 10d");
        var mPt = CreateUser(UserRole.Member, baseTime, "PT 4d");
        db.Users.AddRange(m4, m1, m10, mPt);

        var sub4d = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m4.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-26),
            EndAt = baseTime.AddDays(4),
            CreatedAt = baseTime.AddDays(-26),
            UpdatedAt = baseTime.AddDays(-26)
        };
        var sub1d = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m1.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-29),
            EndAt = baseTime.AddDays(1),
            CreatedAt = baseTime.AddDays(-29),
            UpdatedAt = baseTime.AddDays(-29)
        };
        var sub10d = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m10.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-20),
            EndAt = baseTime.AddDays(10),
            CreatedAt = baseTime.AddDays(-20),
            UpdatedAt = baseTime.AddDays(-20)
        };
        var ptSub4d = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = mPt.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-26),
            EndAt = baseTime.AddDays(4),
            TotalSessions = 10,
            UsedSessions = 1,
            CreatedAt = baseTime.AddDays(-26),
            UpdatedAt = baseTime.AddDays(-26)
        };
        db.Subscriptions.AddRange(sub4d, sub1d, sub10d, ptSub4d);
        await db.SaveChangesAsync();

        var (_, jobs, _, _) = CreateSut(db, clock);

        var firstRun = await jobs.SendExpiringSubscriptionRemindersAsync();
        var secondRun = await jobs.SendExpiringSubscriptionRemindersAsync();

        Assert.Equal(1, firstRun);
        Assert.Equal(0, secondRun);

        var notif = await db.Notifications.SingleAsync();
        Assert.Equal(m4.Id, notif.UserId);
        Assert.Equal(NotificationType.SubscriptionExpiring, notif.Type);
        Assert.Equal("/member/plans", notif.DeepLink);
        Assert.Equal($"sub-expiring:{sub4d.Id}:2026-12-22", notif.DedupeKey);
    }

    [Fact]
    public async Task RunSubscriptionLifecycleDailyAsync_ExpiresDepletesAndAutoUnfreezesProperly()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 17, 5, 0, TimeSpan.Zero); // 2026-12-23 00:05 ICT
        var todayVn = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(baseTime).DateTime);
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var m1 = CreateUser(UserRole.Member, baseTime, "HV Hết Hạn");
        var m2 = CreateUser(UserRole.Member, baseTime, "PT Hết Buổi");
        var m3 = CreateUser(UserRole.Member, baseTime, "HV Bảo Lưu Quá Hạn");
        var m4 = CreateUser(UserRole.Member, baseTime, "HV Bảo Lưu Còn Hạn");
        db.Users.AddRange(m1, m2, m3, m4);

        var overdueHv = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m1.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-30),
            EndAt = baseTime.AddMinutes(-1),
            CreatedAt = baseTime.AddDays(-30),
            UpdatedAt = baseTime.AddDays(-30)
        };
        var depletedPt = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m2.Id,
            Kind = SubscriptionKind.Pt,
            Status = SubscriptionRecordStatus.Active,
            StartAt = baseTime.AddDays(-15),
            EndAt = baseTime.AddDays(15),
            TotalSessions = 10,
            UsedSessions = 10,
            CreatedAt = baseTime.AddDays(-15),
            UpdatedAt = baseTime.AddDays(-15)
        };
        var frozenExpiredSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m3.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Frozen,
            StartAt = baseTime.AddDays(-40),
            EndAt = baseTime.AddDays(30),
            FreezeUsed = true,
            FrozenAt = baseTime.AddDays(-10),
            CreatedAt = baseTime.AddDays(-40),
            UpdatedAt = baseTime.AddDays(-10)
        };
        var frozenExpiredRecord = new FreezeRecord
        {
            Id = Guid.NewGuid(),
            SubscriptionId = frozenExpiredSub.Id,
            RequestedByUserId = m3.Id,
            StartDate = todayVn.AddDays(-10),
            EndDate = todayVn.AddDays(-1),
            ActualDays = 10,
            Status = FreezeStatus.Active,
            CreatedAt = baseTime.AddDays(-10),
            UpdatedAt = baseTime.AddDays(-10)
        };
        var frozenActiveSub = new Subscription
        {
            Id = Guid.NewGuid(),
            MemberId = m4.Id,
            Kind = SubscriptionKind.Hv,
            Status = SubscriptionRecordStatus.Frozen,
            StartAt = baseTime.AddDays(-40),
            EndAt = baseTime.AddDays(30),
            FreezeUsed = true,
            FrozenAt = baseTime.AddDays(-2),
            CreatedAt = baseTime.AddDays(-40),
            UpdatedAt = baseTime.AddDays(-2)
        };
        var frozenActiveRecord = new FreezeRecord
        {
            Id = Guid.NewGuid(),
            SubscriptionId = frozenActiveSub.Id,
            RequestedByUserId = m4.Id,
            StartDate = todayVn.AddDays(-2),
            EndDate = todayVn,
            ActualDays = 3,
            Status = FreezeStatus.Active,
            CreatedAt = baseTime.AddDays(-2),
            UpdatedAt = baseTime.AddDays(-2)
        };

        db.Subscriptions.AddRange(overdueHv, depletedPt, frozenExpiredSub, frozenActiveSub);
        db.FreezeRecords.AddRange(frozenExpiredRecord, frozenActiveRecord);
        await db.SaveChangesAsync();

        var (_, jobs, _, _) = CreateSut(db, clock);
        var result = await jobs.RunSubscriptionLifecycleDailyAsync();

        Assert.Equal(1, result.ExpiredCount);
        Assert.Equal(1, result.DepletedCount);
        Assert.Equal(1, result.UnfrozenCount);

        Assert.Equal(SubscriptionRecordStatus.Expired, (await db.Subscriptions.FindAsync(overdueHv.Id))!.Status);
        Assert.Equal(SubscriptionRecordStatus.Depleted, (await db.Subscriptions.FindAsync(depletedPt.Id))!.Status);

        var reloadedUnfrozen = await db.Subscriptions.FindAsync(frozenExpiredSub.Id);
        var reloadedFreeze = await db.FreezeRecords.FindAsync(frozenExpiredRecord.Id);
        Assert.Equal(SubscriptionRecordStatus.Active, reloadedUnfrozen!.Status);
        Assert.Null(reloadedUnfrozen.FrozenAt);
        Assert.Equal(FreezeStatus.Completed, reloadedFreeze!.Status);
        Assert.Equal(baseTime, reloadedFreeze.UnfrozenAt);

        Assert.Equal(SubscriptionRecordStatus.Frozen, (await db.Subscriptions.FindAsync(frozenActiveSub.Id))!.Status);
        Assert.Equal(FreezeStatus.Active, (await db.FreezeRecords.FindAsync(frozenActiveRecord.Id))!.Status);
    }

    [Fact]
    public async Task CleanupNotificationsAsync_DeletesOldReadAndExpiredAndKeepsRecent()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 20, 0, 0, TimeSpan.Zero); // 03:00 ICT
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var member = CreateUser(UserRole.Member, baseTime, "HV Cleanup");
        db.Users.Add(member);

        var oldRead = new Notification
        {
            UserId = member.Id,
            Type = NotificationType.System,
            Title = "Đã đọc > 30 ngày",
            Body = "Nên xóa",
            IsRead = true,
            ReadAt = baseTime.AddDays(-31),
            ExpiresAt = baseTime.AddDays(50),
            CreatedAt = baseTime.AddDays(-40)
        };
        var expiredUnread = new Notification
        {
            UserId = member.Id,
            Type = NotificationType.System,
            Title = "Hết hạn 90 ngày",
            Body = "Nên xóa",
            IsRead = false,
            ReadAt = null,
            ExpiresAt = baseTime.AddSeconds(-1),
            CreatedAt = baseTime.AddDays(-90)
        };
        var recentRead = new Notification
        {
            UserId = member.Id,
            Type = NotificationType.System,
            Title = "Đã đọc 5 ngày",
            Body = "Giữ lại",
            IsRead = true,
            ReadAt = baseTime.AddDays(-5),
            ExpiresAt = baseTime.AddDays(80),
            CreatedAt = baseTime.AddDays(-10)
        };
        var recentUnread = new Notification
        {
            UserId = member.Id,
            Type = NotificationType.System,
            Title = "Chưa đọc 20 ngày",
            Body = "Giữ lại",
            IsRead = false,
            ReadAt = null,
            ExpiresAt = baseTime.AddDays(70),
            CreatedAt = baseTime.AddDays(-20)
        };

        db.Notifications.AddRange(oldRead, expiredUnread, recentRead, recentUnread);
        await db.SaveChangesAsync();

        var (_, jobs, _, _) = CreateSut(db, clock);
        var deleted = await jobs.CleanupNotificationsAsync();

        Assert.Equal(2, deleted);
        var remaining = await db.Notifications.OrderBy(n => n.Id).ToListAsync();
        Assert.Equal(2, remaining.Count);
        Assert.Contains(remaining, n => n.Title == "Đã đọc 5 ngày");
        Assert.Contains(remaining, n => n.Title == "Chưa đọc 20 ngày");
    }

    [Fact]
    public async Task DispatchRetentionNotificationAsync_EnforcesHardCapOfOnePer7Days()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var admin = CreateUser(UserRole.Admin, baseTime, "Admin");
        var member = CreateUser(UserRole.Member, baseTime, "HV Retention");
        db.Users.AddRange(admin, member);
        await db.SaveChangesAsync();

        var (service, _, _, _) = CreateSut(db, clock);

        var first = await service.DispatchRetentionNotificationAsync(
            member.Id,
            "Chúng tôi nhớ bạn!",
            "Hãy quay lại tập luyện để duy trì phong độ.",
            admin.Id,
            "Chiến dịch giữ chân Q4");
        Assert.Equal(NotificationType.Retention.ToString(), first.Type);
        Assert.Equal("/member", first.DeepLink);

        clock.Advance(TimeSpan.FromDays(3));
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.DispatchRetentionNotificationAsync(
                member.Id,
                "Nhắc lại sớm",
                "Không được vượt ngưỡng 1/7 ngày",
                admin.Id,
                null));
        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("RETENTION_RATE_LIMITED", ex.Code);

        clock.Advance(TimeSpan.FromDays(5)); // tổng 8 ngày sau lần đầu
        var third = await service.DispatchRetentionNotificationAsync(
            member.Id,
            "Chào tuần mới",
            "Ưu đãi đặc biệt dành cho bạn.",
            admin.Id,
            "Đã qua 8 ngày");
        Assert.NotNull(third);
        Assert.Equal(2, await db.RetentionDispatchLogs.CountAsync());
        Assert.Equal(2, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task MarkAsReadAsync_DecrementsUnreadNotifiesRealtimeAndBlocksOtherUser()
    {
        var baseTime = new DateTimeOffset(2026, 12, 22, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var owner = CreateUser(UserRole.Member, baseTime, "Chủ sở hữu");
        var stranger = CreateUser(UserRole.Member, baseTime, "Người khác");
        db.Users.AddRange(owner, stranger);
        await db.SaveChangesAsync();

        var (service, _, realtime, _) = CreateSut(db, clock);

        var n1 = await service.CreateAndDispatchAsync(owner.Id, NotificationType.System, "TB 1", "Nội dung 1");
        var n2 = await service.CreateAndDispatchAsync(owner.Id, NotificationType.System, "TB 2", "Nội dung 2");
        Assert.Equal(2, await service.GetUnreadCountAsync(owner.Id));

        var forbidden = await Assert.ThrowsAsync<DomainException>(() =>
            service.MarkAsReadAsync(stranger.Id, n1!.Id));
        Assert.Equal(403, forbidden.StatusCode);
        Assert.Equal("FORBIDDEN", forbidden.Code);

        var read = await service.MarkAsReadAsync(owner.Id, n1!.Id);
        Assert.True(read.IsRead);
        Assert.Equal(baseTime, read.ReadAt);
        Assert.Equal(1, await service.GetUnreadCountAsync(owner.Id));
        Assert.Single(realtime.UnreadChanges);
        Assert.Equal(1, realtime.UnreadChanges[0].UnreadCount);

        var listUnreadOnly = await service.ListUserNotificationsAsync(owner.Id, unreadOnly: true);
        Assert.Single(listUnreadOnly.Items);
        Assert.Equal(n2!.Id, listUnreadOnly.Items[0].Id);
        Assert.Equal(1, listUnreadOnly.UnreadCount);

        var readAllCount = await service.MarkAllAsReadAsync(owner.Id);
        Assert.Equal(1, readAllCount);
        Assert.Equal(0, await service.GetUnreadCountAsync(owner.Id));
        Assert.Equal(2, realtime.UnreadChanges.Count);
        Assert.Equal(0, realtime.UnreadChanges[1].UnreadCount);
    }

    [Fact]
    public void VapidWebPushClient_GeneratesAndReusesDevKeysInDevelopment()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"sf-vapid-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection()
                .Build();
            var env = new TestHostEnvironment
            {
                EnvironmentName = Microsoft.Extensions.Hosting.Environments.Development,
                ContentRootPath = tempDir
            };

            using var firstClient = new VapidWebPushClient(
                config,
                env,
                NullLogger<VapidWebPushClient>.Instance);
            Assert.False(string.IsNullOrWhiteSpace(firstClient.VapidPublicKey));
            Assert.True(File.Exists(Path.Combine(tempDir, ".vapid-dev-keys.json")));

            using var secondClient = new VapidWebPushClient(
                config,
                env,
                NullLogger<VapidWebPushClient>.Instance);
            Assert.Equal(firstClient.VapidPublicKey, secondClient.VapidPublicKey);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PtBookingService_DispatchesNotificationsOnCreateAndApprove()
    {
        var baseTime = VietnamTime.NowUtc;
        var clock = new FakeTimeProvider(baseTime);
        await using var db = CreateDbContext();

        var pt = CreateUser(UserRole.PT, baseTime, "HLV Thông Báo");
        var member = CreateUser(UserRole.Member, baseTime, "HV Thông Báo");
        db.Users.AddRange(pt, member);
        db.PtProfiles.Add(new PtProfile
        {
            UserId = pt.Id,
            Tier = PtTier.Senior,
            BaseSalaryVnd = 7_000_000m,
            SessionRateVnd = 250_000m,
            CommissionPercent = 8m,
            IsActive = true,
            CreatedAt = baseTime,
            UpdatedAt = baseTime
        });

        for (var dow = 0; dow <= 6; dow++)
        {
            db.PtWeeklyAvailabilities.Add(new PtWeeklyAvailability
            {
                Id = Guid.NewGuid(),
                PtId = pt.Id,
                DayOfWeek = dow,
                StartTime = new TimeOnly(6, 0),
                EndTime = new TimeOnly(22, 0),
                IsActive = true,
                CreatedAt = baseTime,
                UpdatedAt = baseTime
            });
        }

        var hvPlan = new MembershipPlan
        {
            Id = Guid.NewGuid(),
            Name = "HV 1T",
            DurationDays = 30,
            DurationMonths = 1,
            PriceVnd = 1_000_000m,
            CreatedAt = baseTime,
            UpdatedAt = baseTime
        };
        var ptPkg = new PtPackage
        {
            Id = Guid.NewGuid(),
            Name = "PT 10B",
            TotalSessions = 10,
            ValidityDays = 90,
            PriceVnd = 4_000_000m,
            CreatedAt = baseTime,
            UpdatedAt = baseTime
        };
        db.MembershipPlans.Add(hvPlan);
        db.PtPackages.Add(ptPkg);

        db.Subscriptions.AddRange(
            new Subscription
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Kind = SubscriptionKind.Hv,
                MembershipPlanId = hvPlan.Id,
                Status = SubscriptionRecordStatus.Active,
                StartAt = baseTime.AddDays(-1),
                EndAt = baseTime.AddDays(30),
                DurationMonthsSnapshot = 1,
                CreatedAt = baseTime,
                UpdatedAt = baseTime
            },
            new Subscription
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                Kind = SubscriptionKind.Pt,
                PtPackageId = ptPkg.Id,
                Status = SubscriptionRecordStatus.Active,
                StartAt = baseTime.AddDays(-1),
                EndAt = baseTime.AddDays(60),
                TotalSessions = 10,
                UsedSessions = 0,
                HeldSessions = 0,
                AssignedPtId = pt.Id,
                SellerPtId = pt.Id,
                CommissionRateSnapshot = 8m,
                CreatedAt = baseTime,
                UpdatedAt = baseTime
            });
        await db.SaveChangesAsync();

        var (notifService, _, realtime, _) = CreateSut(db, clock);
        var bookingService = new PtBookingService(
            db,
            new DatabaseSubscriptionGateService(db),
            new EventLogService(db),
            violationRecorders: null,
            notificationService: notifService);

        var startDate = VietnamTime.Today.AddDays(2);
        var startAt = new DateTimeOffset(startDate.Year, startDate.Month, startDate.Day, 10, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        var booking = await bookingService.CreateBookingAsync(member.Id, new SmartFitness.Core.DTOs.Booking.CreateBookingRequest(pt.Id, startAt));

        Assert.Single(realtime.Received, r => r.UserId == pt.Id && r.Dto.Type == nameof(NotificationType.BookingUpdate));

        await bookingService.ApproveBookingAsync(pt.Id, booking.Id);
        Assert.Single(realtime.Received, r => r.UserId == member.Id && r.Dto.Type == nameof(NotificationType.BookingUpdate));
    }

    private sealed class TestHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Microsoft.Extensions.Hosting.Environments.Development;
        public string ApplicationName { get; set; } = "SmartFitness.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}

using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.BackgroundJobs;

public sealed class MaintenanceBackgroundJobs(
    SmartFitnessDbContext dbContext,
    INotificationService notificationService,
    IEventLogService eventLogService,
    TimeProvider? timeProvider = null,
    IChatRealtimeNotifier? chatRealtimeNotifier = null)
{
    public const int CleanupBatchSize = 500;
    public const int ReadCleanupDays = 30;
    public const int PtReminderMinMinutesAhead = 60;
    public const int PtReminderMaxMinutesAhead = 120;
    public const int ExpiringSubscriptionMinDaysAhead = 3;
    public const int ExpiringSubscriptionMaxDaysAhead = 5;

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    /// <summary>
    /// REQ-36 / BR-28: Gửi nhắc lịch PT đã duyệt sắp diễn ra trong vòng 60–120 phút tới
    /// cho cả Hội viên và PT (idempotent qua dedupe_key).
    /// </summary>
    public async Task<int> SendPtRemindersAsync(CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var windowStart = nowUtc.AddMinutes(PtReminderMinMinutesAhead);
        var windowEnd = nowUtc.AddMinutes(PtReminderMaxMinutesAhead);

        var bookings = await dbContext.PtBookings
            .AsNoTracking()
            .Where(b =>
                b.Status == PtBookingStatus.Approved &&
                b.StartAt >= windowStart &&
                b.StartAt <= windowEnd)
            .OrderBy(b => b.StartAt)
            .ToListAsync(ct);

        if (bookings.Count == 0)
        {
            return 0;
        }

        var sentCount = 0;

        foreach (var booking in bookings)
        {
            var startTimeVn = VietnamTime.FormatTime(booking.StartAt);
            var startDateVn = VietnamTime.FormatDate(booking.StartAt);

            var memberNotif = await notificationService.CreateAndDispatchAsync(
                booking.MemberId,
                NotificationType.PtReminder,
                "Nhắc lịch tập PT sắp diễn ra",
                $"Bạn có buổi tập PT vào lúc {startTimeVn} ngày {startDateVn}. Vui lòng đến đúng giờ.",
                deepLink: "/member/bookings",
                dedupeKey: $"pt-reminder:{booking.Id}:{booking.MemberId}",
                ct: ct);
            if (memberNotif is not null)
            {
                sentCount++;
            }

            var ptNotif = await notificationService.CreateAndDispatchAsync(
                booking.PtId,
                NotificationType.PtReminder,
                "Nhắc lịch dạy PT sắp diễn ra",
                $"Bạn có buổi dạy PT vào lúc {startTimeVn} ngày {startDateVn}. Vui lòng chuẩn bị sẵn sàng.",
                deepLink: "/pt/schedule",
                dedupeKey: $"pt-reminder:{booking.Id}:{booking.PtId}",
                ct: ct);
            if (ptNotif is not null)
            {
                sentCount++;
            }
        }

        if (sentCount > 0)
        {
            await eventLogService.LogAsync(
                actorId: null,
                actorRole: "System",
                action: "PT_REMINDERS_SENT_BATCH",
                entity: "notifications",
                entityId: null,
                metadata: new { bookingCount = bookings.Count, sentCount },
                ipAddress: null,
                ct: ct);
        }

        return sentCount;
    }

    /// <summary>
    /// REQ-36 / BR-28: Gửi nhắc gia hạn gói hội viên còn hiệu lực từ 3 đến 5 ngày nữa
    /// (idempotent theo ngày Việt Nam qua dedupe_key).
    /// </summary>
    public async Task<int> SendExpiringSubscriptionRemindersAsync(CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var todayVn = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(nowUtc).DateTime);
        var windowStart = nowUtc.AddDays(ExpiringSubscriptionMinDaysAhead);
        var windowEnd = nowUtc.AddDays(ExpiringSubscriptionMaxDaysAhead);

        var expiringSubs = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(s =>
                s.Kind == SubscriptionKind.Hv &&
                s.Status == SubscriptionRecordStatus.Active &&
                s.EndAt >= windowStart &&
                s.EndAt <= windowEnd)
            .OrderBy(s => s.EndAt)
            .ToListAsync(ct);

        if (expiringSubs.Count == 0)
        {
            return 0;
        }

        var sentCount = 0;

        foreach (var sub in expiringSubs)
        {
            var endDateVn = VietnamTime.FormatDate(sub.EndAt);
            var created = await notificationService.CreateAndDispatchAsync(
                sub.MemberId,
                NotificationType.SubscriptionExpiring,
                "Gói hội viên sắp hết hạn",
                $"Gói hội viên của bạn sẽ hết hạn vào ngày {endDateVn}. Hãy gia hạn để không gián đoạn luyện tập.",
                deepLink: "/member/plans",
                dedupeKey: $"sub-expiring:{sub.Id}:{todayVn:yyyy-MM-dd}",
                ct: ct);

            if (created is not null)
            {
                sentCount++;
            }
        }

        if (sentCount > 0)
        {
            await eventLogService.LogAsync(
                actorId: null,
                actorRole: "System",
                action: "SUBSCRIPTION_EXPIRING_REMINDERS_BATCH",
                entity: "notifications",
                entityId: null,
                metadata: new
                {
                    candidateCount = expiringSubs.Count,
                    sentCount,
                    dateVn = todayVn.ToString("yyyy-MM-dd")
                },
                ipAddress: null,
                ct: ct);
        }

        return sentCount;
    }

    /// <summary>
    /// Vòng đời gói tập hàng ngày (00:05 giờ Việt Nam):
    /// hết hạn gói quá EndAt, chuyển Depleted cho gói PT hết buổi,
    /// và tự động mở bảo lưu khi FreezeRecord đã qua EndDate.
    /// </summary>
    public async Task<SubscriptionLifecycleResult> RunSubscriptionLifecycleDailyAsync(
        CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var todayVn = DateOnly.FromDateTime(VietnamTime.ToVietnamTime(nowUtc).DateTime);

        var expiredSubs = await dbContext.Subscriptions
            .Where(s =>
                s.Status == SubscriptionRecordStatus.Active &&
                s.EndAt <= nowUtc)
            .ToListAsync(ct);

        foreach (var sub in expiredSubs)
        {
            sub.Status = SubscriptionRecordStatus.Expired;
            sub.UpdatedAt = nowUtc;
        }

        var depletedSubs = await dbContext.Subscriptions
            .Where(s =>
                s.Kind == SubscriptionKind.Pt &&
                s.Status == SubscriptionRecordStatus.Active &&
                s.EndAt > nowUtc &&
                s.TotalSessions.HasValue &&
                s.UsedSessions >= s.TotalSessions.Value)
            .ToListAsync(ct);

        foreach (var sub in depletedSubs)
        {
            sub.Status = SubscriptionRecordStatus.Depleted;
            sub.UpdatedAt = nowUtc;
        }

        var overdueFreezes = await dbContext.FreezeRecords
            .Include(f => f.Subscription)
            .Where(f =>
                f.Status == FreezeStatus.Active &&
                f.EndDate < todayVn &&
                f.Subscription != null &&
                f.Subscription.Kind == SubscriptionKind.Hv &&
                f.Subscription.Status == SubscriptionRecordStatus.Frozen)
            .ToListAsync(ct);

        var unfrozenSubIds = new HashSet<Guid>();
        var unfrozenMemberIds = new HashSet<Guid>();
        foreach (var freeze in overdueFreezes)
        {
            freeze.Status = FreezeStatus.Completed;
            freeze.UnfrozenAt = nowUtc;
            freeze.UpdatedAt = nowUtc;

            var sub = freeze.Subscription!;
            if (unfrozenSubIds.Add(sub.Id))
            {
                sub.Status = SubscriptionRecordStatus.Active;
                sub.FrozenAt = null;
                sub.UpdatedAt = nowUtc;
                if (sub.EndAt > nowUtc)
                {
                    unfrozenMemberIds.Add(sub.MemberId);
                }
            }
        }

        var unlockedThreads = new List<SmartFitness.Core.Entities.DirectChatThread>();
        if (unfrozenMemberIds.Count > 0)
        {
            var frozenThreads = await dbContext.DirectChatThreads
                .Include(t => t.Subscription)
                .Where(t =>
                    unfrozenMemberIds.Contains(t.MemberId) &&
                    t.IsReadOnly &&
                    t.ReadOnlyReason == SmartFitness.Infra.Services.DirectChatService.ReasonMembershipFrozen)
                .ToListAsync(ct);

            foreach (var thread in frozenThreads)
            {
                var ptSub = thread.Subscription;
                var ptStillUsable = ptSub is not null &&
                    ptSub.Status == SubscriptionRecordStatus.Active &&
                    ptSub.EndAt > nowUtc &&
                    ptSub.AssignedPtId == thread.PtId &&
                    (!ptSub.TotalSessions.HasValue || ptSub.UsedSessions < ptSub.TotalSessions.Value);

                if (ptStillUsable)
                {
                    thread.IsReadOnly = false;
                    thread.ReadOnlyReason = null;
                    thread.UpdatedAt = nowUtc;
                    unlockedThreads.Add(thread);
                }
            }
        }

        var totalChanges = expiredSubs.Count + depletedSubs.Count + unfrozenSubIds.Count + unlockedThreads.Count;
        if (totalChanges == 0)
        {
            return new SubscriptionLifecycleResult(0, 0, 0);
        }

        await dbContext.SaveChangesAsync(ct);

        if (chatRealtimeNotifier is not null)
        {
            foreach (var thread in unlockedThreads)
            {
                try
                {
                    await chatRealtimeNotifier.NotifyThreadReadOnlyChangedAsync(thread.Id, false, null, ct);
                }
                catch
                {
                    // Bỏ qua lỗi SignalR phụ trong cron nền.
                }
            }
        }

        var result = new SubscriptionLifecycleResult(
            expiredSubs.Count,
            depletedSubs.Count,
            unfrozenSubIds.Count);

        await eventLogService.LogAsync(
            actorId: null,
            actorRole: "System",
            action: "SUBSCRIPTION_LIFECYCLE_DAILY_COMPLETED",
            entity: "subscriptions",
            entityId: null,
            metadata: new
            {
                expiredCount = result.ExpiredCount,
                depletedCount = result.DepletedCount,
                unfrozenCount = result.UnfrozenCount,
                dateVn = todayVn.ToString("yyyy-MM-dd")
            },
            ipAddress: null,
            ct: ct);

        return result;
    }

    /// <summary>
    /// BR-28: Dọn dẹp thông báo đã đọc quá 30 ngày hoặc đã hết hạn lưu trữ (90 ngày).
    /// </summary>
    public async Task<int> CleanupNotificationsAsync(CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var readCutoff = nowUtc.AddDays(-ReadCleanupDays);
        var totalDeleted = 0;

        while (true)
        {
            var batch = await dbContext.Notifications
                .Where(n =>
                    (n.IsRead && n.ReadAt != null && n.ReadAt <= readCutoff) ||
                    n.ExpiresAt <= nowUtc)
                .OrderBy(n => n.Id)
                .Take(CleanupBatchSize)
                .ToListAsync(ct);

            if (batch.Count == 0)
            {
                break;
            }

            dbContext.Notifications.RemoveRange(batch);
            await dbContext.SaveChangesAsync(ct);
            totalDeleted += batch.Count;

            if (batch.Count < CleanupBatchSize)
            {
                break;
            }
        }

        if (totalDeleted > 0)
        {
            await eventLogService.LogAsync(
                actorId: null,
                actorRole: "System",
                action: "NOTIFICATIONS_CLEANUP_BATCH",
                entity: "notifications",
                entityId: null,
                metadata: new { deletedCount = totalDeleted },
                ipAddress: null,
                ct: ct);
        }

        return totalDeleted;
    }

    /// <summary>
    /// Gửi Web Push nhắc uống nước định kỳ từ máy chủ cho các hội viên đã chủ động bật Nhắc uống.
    /// </summary>
    public async Task<int> SendWaterRemindersAsync(CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var nowVn = VietnamTime.ToVietnamTime(nowUtc);
        var currentHourVn = nowVn.Hour;

        var activePrefs = await dbContext.MemberPwaPreferences
            .Where(p =>
                p.WaterReminderEnabled &&
                currentHourVn >= p.WaterReminderStartHour &&
                currentHourVn < p.WaterReminderEndHour)
            .ToListAsync(ct);

        if (activePrefs.Count == 0)
        {
            return 0;
        }

        var sentCount = 0;
        foreach (var pref in activePrefs)
        {
            if (pref.LastWaterReminderSentAt.HasValue &&
                (nowUtc - pref.LastWaterReminderSentAt.Value).TotalMinutes < pref.WaterReminderIntervalMinutes)
            {
                continue;
            }

            var hasPushSub = await dbContext.PushSubscriptionRecords
                .AsNoTracking()
                .AnyAsync(s => s.UserId == pref.MemberId, ct);
            if (!hasPushSub)
            {
                continue;
            }

            var totalMinutes = nowUtc.ToUnixTimeSeconds() / 60;
            var slotBucket = (long)(totalMinutes / Math.Max(30, pref.WaterReminderIntervalMinutes));
            var dto = await notificationService.CreateAndDispatchAsync(
                pref.MemberId,
                NotificationType.WaterReminder,
                "Nhắc uống nước",
                "Đã đến giờ bổ sung 250 ml nước để cơ thể luôn đủ nước cho buổi tập!",
                deepLink: "/member/nutrition?sheet=water",
                dedupeKey: $"water-reminder:{pref.MemberId:N}:{slotBucket}",
                ct: ct);

            if (dto is not null)
            {
                pref.LastWaterReminderSentAt = nowUtc;
                pref.UpdatedAt = nowUtc;
                sentCount++;
            }
        }

        if (sentCount > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        return sentCount;
    }
}

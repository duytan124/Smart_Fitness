using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class NullNotificationRealtimeNotifier : INotificationRealtimeNotifier
{
    public Task NotifyReceivedAsync(
        Guid userId,
        NotificationDto dto,
        int unreadCount,
        CancellationToken ct = default) => Task.CompletedTask;

    public Task NotifyUnreadCountChangedAsync(
        Guid userId,
        int unreadCount,
        CancellationToken ct = default) => Task.CompletedTask;
}

public sealed class NotificationService(
    SmartFitnessDbContext dbContext,
    INotificationRealtimeNotifier realtimeNotifier,
    IWebPushClient webPushClient,
    IEventLogService eventLogService,
    ILogger<NotificationService> logger,
    TimeProvider? timeProvider = null) : INotificationService
{
    public const int RetentionDays = 90;
    public const int RetentionCooldownDays = 7;
    public const int DefaultListLimit = 30;
    public const int MaxListLimit = 100;
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 1000;
    public const int MaxDeepLinkLength = 300;
    public const int MaxDedupeKeyLength = 128;
    public const int MaxEndpointLength = 1000;
    public const int MaxP256dhLength = 256;
    public const int MaxAuthLength = 128;
    public const int MaxUserAgentLength = 300;
    public const int MaxRetentionNoteLength = 500;
    public const string RetentionDefaultChannel = "InApp+Push";
    public const string RetentionDefaultDeepLink = "/member";

    private DateTimeOffset UtcNow => timeProvider?.GetUtcNow() ?? VietnamTime.NowUtc;

    public async Task<NotificationDto?> CreateAndDispatchAsync(
        Guid userId,
        NotificationType type,
        string title,
        string body,
        string? deepLink = null,
        string? dedupeKey = null,
        CancellationToken ct = default)
    {
        var normalizedTitle = NormalizeRequired(title, MaxTitleLength, "Tiêu đề thông báo không được để trống.");
        var normalizedBody = NormalizeRequired(body, MaxBodyLength, "Nội dung thông báo không được để trống.");
        var normalizedDeepLink = NormalizeOptional(deepLink, MaxDeepLinkLength);
        var normalizedDedupeKey = NormalizeOptional(dedupeKey, MaxDedupeKeyLength);

        if (normalizedDedupeKey is not null)
        {
            var exists = await dbContext.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.DedupeKey == normalizedDedupeKey, ct);
            if (exists)
            {
                return null;
            }
        }

        var nowUtc = UtcNow;
        var entity = new Notification
        {
            UserId = userId,
            Type = type,
            Title = normalizedTitle,
            Body = normalizedBody,
            DeepLink = normalizedDeepLink,
            DedupeKey = normalizedDedupeKey,
            IsRead = false,
            ReadAt = null,
            ExpiresAt = nowUtc.AddDays(RetentionDays),
            CreatedAt = nowUtc
        };

        dbContext.Notifications.Add(entity);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (normalizedDedupeKey is not null)
        {
            dbContext.Entry(entity).State = EntityState.Detached;
            var duplicated = await dbContext.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.DedupeKey == normalizedDedupeKey, ct);
            if (duplicated)
            {
                return null;
            }

            throw;
        }

        var dto = MapToDto(entity);
        var unreadCount = await GetUnreadCountAsync(userId, ct);

        try
        {
            await realtimeNotifier.NotifyReceivedAsync(userId, dto, unreadCount, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Không thể đẩy thông báo thời gian thực qua SignalR cho user={UserId}, notificationId={NotificationId}.",
                userId,
                entity.Id);
        }

        var subscriptions = await dbContext.PushSubscriptionRecords
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);

        foreach (var sub in subscriptions)
        {
            try
            {
                await webPushClient.SendAsync(sub, normalizedTitle, normalizedBody, normalizedDeepLink, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Không thể gửi Web Push cho user={UserId}, subscription={SubscriptionId}, notificationId={NotificationId}.",
                    userId,
                    sub.Id,
                    entity.Id);
            }
        }

        return dto;
    }

    public async Task<NotificationDto> DispatchRetentionNotificationAsync(
        Guid memberId,
        string title,
        string body,
        Guid? approvedByUserId,
        string? note,
        CancellationToken ct = default)
    {
        var normalizedTitle = NormalizeRequired(title, MaxTitleLength, "Tiêu đề thông báo không được để trống.");
        var normalizedBody = NormalizeRequired(body, MaxBodyLength, "Nội dung thông báo không được để trống.");
        var normalizedNote = NormalizeOptional(note, MaxRetentionNoteLength);

        var memberExists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == memberId, ct);
        if (!memberExists)
        {
            throw new DomainException("MEMBER_NOT_FOUND", "Không tìm thấy hội viên.", 404);
        }

        var nowUtc = UtcNow;
        var cooldownCutoff = nowUtc.AddDays(-RetentionCooldownDays);

        var recentlyDispatched = await dbContext.RetentionDispatchLogs
            .AsNoTracking()
            .AnyAsync(l => l.MemberId == memberId && l.DispatchedAt > cooldownCutoff, ct);
        if (recentlyDispatched)
        {
            throw new DomainException(
                "RETENTION_RATE_LIMITED",
                "Hội viên đã nhận thông báo giữ chân trong vòng 7 ngày qua. Không được gửi thêm.",
                429);
        }

        var log = new RetentionDispatchLog
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            DispatchedAt = nowUtc,
            Channel = RetentionDefaultChannel,
            ApprovedByUserId = approvedByUserId,
            Note = normalizedNote
        };

        dbContext.RetentionDispatchLogs.Add(log);

        var dto = await CreateAndDispatchAsync(
            memberId,
            NotificationType.Retention,
            normalizedTitle,
            normalizedBody,
            RetentionDefaultDeepLink,
            dedupeKey: null,
            ct)
            ?? throw new DomainException(
                "NOTIFICATION_DISPATCH_FAILED",
                "Không thể tạo thông báo giữ chân cho hội viên.",
                500);

        await eventLogService.LogAsync(
            actorId: approvedByUserId,
            actorRole: approvedByUserId.HasValue ? "Admin" : "System",
            action: "RETENTION_NOTIFICATION_DISPATCHED",
            entity: "retention_dispatch_logs",
            entityId: log.Id.ToString("D"),
            metadata: new
            {
                memberId,
                notificationId = dto.Id,
                channel = log.Channel,
                approvedByUserId
            },
            ipAddress: null,
            ct: ct);

        return dto;
    }

    public async Task<NotificationListDto> ListUserNotificationsAsync(
        Guid userId,
        bool unreadOnly = false,
        int limit = DefaultListLimit,
        CancellationToken ct = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, MaxListLimit);
        var nowUtc = UtcNow;

        IQueryable<Notification> query = dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId && n.ExpiresAt > nowUtc);

        if (unreadOnly)
        {
            query = query.Where(n => !n.IsRead);
        }

        var rows = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Take(clampedLimit)
            .ToListAsync(ct);

        var unreadCount = await GetUnreadCountAsync(userId, ct);
        return new NotificationListDto(rows.Select(MapToDto).ToList(), unreadCount);
    }

    public Task<int> GetUnreadCountAsync(Guid userId, CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        return dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead && n.ExpiresAt > nowUtc, ct);
    }

    public async Task<NotificationDto> MarkAsReadAsync(
        Guid userId,
        long notificationId,
        CancellationToken ct = default)
    {
        var entity = await dbContext.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId, ct)
            ?? throw new DomainException("NOTIFICATION_NOT_FOUND", "Không tìm thấy thông báo.", 404);

        if (entity.UserId != userId)
        {
            throw new DomainException("FORBIDDEN", "Bạn không có quyền truy cập thông báo này.", 403);
        }

        if (!entity.IsRead)
        {
            entity.IsRead = true;
            entity.ReadAt = UtcNow;
            await dbContext.SaveChangesAsync(ct);
        }

        var unreadCount = await GetUnreadCountAsync(userId, ct);
        try
        {
            await realtimeNotifier.NotifyUnreadCountChangedAsync(userId, unreadCount, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Không thể cập nhật số thông báo chưa đọc qua SignalR cho user={UserId}.",
                userId);
        }

        return MapToDto(entity);
    }

    public async Task<int> MarkAllAsReadAsync(Guid userId, CancellationToken ct = default)
    {
        var nowUtc = UtcNow;
        var unreadItems = await dbContext.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync(ct);

        if (unreadItems.Count == 0)
        {
            return 0;
        }

        foreach (var item in unreadItems)
        {
            item.IsRead = true;
            item.ReadAt = nowUtc;
        }

        await dbContext.SaveChangesAsync(ct);

        try
        {
            await realtimeNotifier.NotifyUnreadCountChangedAsync(userId, 0, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Không thể cập nhật số thông báo chưa đọc qua SignalR cho user={UserId}.",
                userId);
        }

        return unreadItems.Count;
    }

    public async Task SavePushSubscriptionAsync(
        Guid userId,
        SavePushSubscriptionRequest req,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(req);

        var endpoint = NormalizeRequired(req.Endpoint, MaxEndpointLength, "Địa chỉ đăng ký Web Push không hợp lệ.");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new DomainException(
                "INVALID_PUSH_SUBSCRIPTION",
                "Địa chỉ đăng ký Web Push phải là đường dẫn HTTP hoặc HTTPS hợp lệ.",
                400);
        }

        var p256dh = NormalizeRequired(req.P256dh, MaxP256dhLength, "Khóa p256dh không được để trống.");
        var auth = NormalizeRequired(req.Auth, MaxAuthLength, "Khóa xác thực auth không được để trống.");
        var userAgent = NormalizeOptional(req.UserAgent, MaxUserAgentLength);

        var nowUtc = UtcNow;
        var existing = await dbContext.PushSubscriptionRecords
            .FirstOrDefaultAsync(s => s.Endpoint == endpoint, ct);

        if (existing is null)
        {
            existing = new PushSubscriptionRecord
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Endpoint = endpoint,
                P256dh = p256dh,
                Auth = auth,
                UserAgent = userAgent,
                CreatedAt = nowUtc
            };
            dbContext.PushSubscriptionRecords.Add(existing);
        }
        else
        {
            existing.UserId = userId;
            existing.P256dh = p256dh;
            existing.Auth = auth;
            existing.UserAgent = userAgent;
            existing.CreatedAt = nowUtc;
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: userId,
            actorRole: null,
            action: "PUSH_SUBSCRIPTION_SAVED",
            entity: "push_subscriptions",
            entityId: existing.Id.ToString("D"),
            metadata: new { subscriptionId = existing.Id },
            ipAddress: null,
            ct: ct);
    }

    public async Task RemovePushSubscriptionAsync(
        Guid userId,
        string endpoint,
        CancellationToken ct = default)
    {
        var normalizedEndpoint = NormalizeRequired(
            endpoint,
            MaxEndpointLength,
            "Địa chỉ đăng ký Web Push không hợp lệ.");

        var existing = await dbContext.PushSubscriptionRecords
            .FirstOrDefaultAsync(s => s.Endpoint == normalizedEndpoint && s.UserId == userId, ct);
        if (existing is null)
        {
            return;
        }

        var subscriptionId = existing.Id;
        dbContext.PushSubscriptionRecords.Remove(existing);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: userId,
            actorRole: null,
            action: "PUSH_SUBSCRIPTION_REMOVED",
            entity: "push_subscriptions",
            entityId: subscriptionId.ToString("D"),
            metadata: new { subscriptionId },
            ipAddress: null,
            ct: ct);
    }

    public string? GetVapidPublicKey() => webPushClient.VapidPublicKey;

    private static NotificationDto MapToDto(Notification entity) =>
        new(
            entity.Id,
            entity.UserId,
            entity.Type.ToString(),
            entity.Type.ToVietnameseLabel(),
            entity.Title,
            entity.Body,
            entity.DeepLink,
            entity.IsRead,
            entity.ReadAt,
            entity.ExpiresAt,
            entity.CreatedAt);

    private static string NormalizeRequired(string? value, int maxLength, string errorMessage)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException("INVALID_NOTIFICATION", errorMessage, 400);
        }

        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }
}

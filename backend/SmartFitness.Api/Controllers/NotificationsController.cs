using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

/// <summary>
/// Quản lý thông báo trong ứng dụng và đăng ký Web Push (REQ-36, REQ-37, BR-36).
/// KHÔNG gắn [RequireActiveMembership] để hội viên hết hạn/bảo lưu vẫn đọc được thông báo.
/// </summary>
[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class NotificationsController(INotificationService notificationService) : ControllerBase
{
    [HttpGet("notifications")]
    public async Task<ActionResult<NotificationListDto>> ListNotifications(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int limit = 30,
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var result = await notificationService.ListUserNotificationsAsync(userId, unreadOnly, limit, ct);
        return Ok(result);
    }

    [HttpGet("notifications/unread-count")]
    public async Task<ActionResult<NotificationUnreadCountDto>> GetUnreadCount(
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var count = await notificationService.GetUnreadCountAsync(userId, ct);
        return Ok(new NotificationUnreadCountDto(count));
    }

    [HttpPost("notifications/{id:long}/read")]
    public async Task<ActionResult<NotificationDto>> MarkAsRead(
        long id,
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var dto = await notificationService.MarkAsReadAsync(userId, id, ct);
        return Ok(dto);
    }

    [HttpPost("notifications/read-all")]
    public async Task<ActionResult<NotificationReadAllResultDto>> MarkAllAsRead(
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var updatedCount = await notificationService.MarkAllAsReadAsync(userId, ct);
        return Ok(new NotificationReadAllResultDto(updatedCount, 0));
    }

    [HttpPost("notifications/test")]
    public async Task<ActionResult<NotificationDto>> SendSelfTestNotification(
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var timeLabel = VietnamTime.FormatTime(VietnamTime.NowUtc);
        var dto = await notificationService.CreateAndDispatchAsync(
            userId,
            NotificationType.System,
            "Kiểm tra thông báo hệ thống",
            $"Thông báo kiểm tra trực tiếp lúc {timeLabel} đã hoạt động (In-app + Web Push).",
            deepLink: null,
            dedupeKey: null,
            ct: ct)
            ?? throw new DomainException("NOTIFICATION_DISPATCH_FAILED", "Không thể gửi thông báo kiểm tra.", 500);

        return Ok(dto);
    }

    [HttpPost("push/subscribe")]
    public async Task<IActionResult> SubscribePush(
        [FromBody] SavePushSubscriptionRequest request,
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        await notificationService.SavePushSubscriptionAsync(userId, request, ct);
        return NoContent();
    }

    [HttpDelete("push/subscribe")]
    public async Task<IActionResult> UnsubscribePush(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RemovePushSubscriptionRequest? request = null,
        [FromQuery] string? endpoint = null,
        CancellationToken ct = default)
    {
        var userId = GetCurrentUserId();
        var targetEndpoint = !string.IsNullOrWhiteSpace(request?.Endpoint)
            ? request.Endpoint
            : endpoint;

        if (string.IsNullOrWhiteSpace(targetEndpoint))
        {
            throw new DomainException(
                "INVALID_PUSH_SUBSCRIPTION",
                "Vui lòng cung cấp địa chỉ đăng ký Web Push cần hủy.",
                400);
        }

        await notificationService.RemovePushSubscriptionAsync(userId, targetEndpoint, ct);
        return NoContent();
    }

    [HttpGet("push/vapid-public-key")]
    public ActionResult<VapidPublicKeyDto> GetVapidPublicKey()
    {
        var publicKey = notificationService.GetVapidPublicKey();
        return Ok(new VapidPublicKeyDto(publicKey, !string.IsNullOrWhiteSpace(publicKey)));
    }

    private Guid GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var userId)
            ? userId
            : throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
    }
}

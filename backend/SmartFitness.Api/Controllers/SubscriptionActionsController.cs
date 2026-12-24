using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/subscriptions")]
[Authorize(Policy = "StaffOrAdmin")]
public sealed class SubscriptionActionsController(
    ISubscriptionActionService subscriptionActionService) : ControllerBase
{
    /// <summary>
    /// Bảo lưu gói hội viên từ 3 tháng trở lên, tối đa 1 lần/gói và 30 ngày (BR-12, TBD-01).
    /// </summary>
    [HttpPost("{id:guid}/freeze")]
    public async Task<ActionResult<FreezeActionResponse>> FreezeSubscription(
        Guid id,
        [FromBody] FreezeSubscriptionRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var result = await subscriptionActionService.FreezeSubscriptionAsync(
            id,
            actorId,
            request,
            ct,
            GetIpAddress());
        return Ok(result);
    }

    /// <summary>
    /// Mở lại sớm gói hội viên đang bảo lưu và điều chỉnh ngày hết hạn theo đúng số ngày đã bảo lưu thực tế.
    /// </summary>
    [HttpPost("{id:guid}/unfreeze")]
    public async Task<ActionResult<FreezeActionResponse>> UnfreezeSubscription(
        Guid id,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var result = await subscriptionActionService.UnfreezeSubscriptionAsync(
            id,
            actorId,
            ct,
            GetIpAddress());
        return Ok(result);
    }

    /// <summary>
    /// Đổi huấn luyện viên phụ trách cho gói PT đang hoạt động; cập nhật luôn người nhận hoa hồng gói PT (SellerPtId) và tỷ lệ hoa hồng sang PT mới.
    /// </summary>
    [HttpPost("{id:guid}/switch-pt")]
    public async Task<ActionResult<SwitchPtResponse>> SwitchPt(
        Guid id,
        [FromBody] SwitchPtRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var result = await subscriptionActionService.SwitchPtAsync(
            id,
            actorId,
            request,
            ct,
            GetIpAddress());
        return Ok(result);
    }

    private Guid GetCurrentActorId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(raw, out var actorId))
        {
            throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
        }

        return actorId;
    }

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

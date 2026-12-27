using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class SubscriptionsController(
    ISubscriptionQueryService subscriptionQueryService,
    IMemberAccessGuard memberAccessGuard) : ControllerBase
{
    /// <summary>
    /// Xem lịch sử và trạng thái gói HV/PT của chính hội viên.
    /// Cố ý không gắn [RequireActiveMembership] để hội viên hết hạn/bảo lưu vẫn xem và gia hạn được (BR-36).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/subscriptions")]
    public async Task<ActionResult<MemberSubscriptionsOverviewDto>> GetMySubscriptions(CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await subscriptionQueryService.GetMemberSubscriptionsAsync(memberId, ct);
        return Ok(result);
    }

    [Authorize(Roles = $"{nameof(UserRole.Staff)},{nameof(UserRole.Admin)},{nameof(UserRole.PT)}")]
    [HttpGet("members/{memberId:guid}/subscriptions")]
    public async Task<ActionResult<MemberSubscriptionsOverviewDto>> GetMemberSubscriptions(
        Guid memberId,
        CancellationToken ct)
    {
        if (User.IsInRole(nameof(UserRole.PT)) &&
            !User.IsInRole(nameof(UserRole.Admin)) &&
            !User.IsInRole(nameof(UserRole.Staff)))
        {
            await memberAccessGuard.EnsurePtCanAccessMemberAsync(GetCurrentUserId(), memberId, ct);
        }

        var result = await subscriptionQueryService.GetMemberSubscriptionsAsync(memberId, ct);
        return Ok(result);
    }

    private Guid GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(raw, out var userId))
        {
            throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
        }

        return userId;
    }
}

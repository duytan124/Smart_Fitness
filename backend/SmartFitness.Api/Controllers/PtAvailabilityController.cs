using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class PtAvailabilityController(IPtAvailabilityService availabilityService) : ControllerBase
{
    /// <summary>
    /// PT xem lịch rảnh hàng tuần của chính mình; Admin truyền ptId để xem theo PT.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpGet("pt/availability")]
    public async Task<ActionResult<IReadOnlyList<PtWeeklyAvailabilityDto>>> GetWeeklyAvailability(
        [FromQuery] Guid? ptId,
        CancellationToken ct)
    {
        var (resolvedPtId, _, _) = ResolveTargetPt(ptId);
        var result = await availabilityService.GetWeeklyAvailabilityAsync(resolvedPtId, ct);
        return Ok(result);
    }

    /// <summary>
    /// PT cập nhật toàn bộ lịch rảnh hàng tuần; Admin truyền ptId để cập nhật thay PT.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPut("pt/availability")]
    public async Task<ActionResult<IReadOnlyList<PtWeeklyAvailabilityDto>>> ReplaceWeeklyAvailability(
        [FromQuery] Guid? ptId,
        [FromBody] ReplaceWeeklyAvailabilityRequest request,
        CancellationToken ct)
    {
        var (resolvedPtId, actorId, actorRole) = ResolveTargetPt(ptId);
        var result = await availabilityService.ReplaceWeeklyAvailabilityAsync(
            resolvedPtId,
            request,
            actorId,
            actorRole,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// PT xem các khung giờ bận đột xuất đã chặn; Admin truyền ptId.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpGet("pt/blocked-slots")]
    public async Task<ActionResult<IReadOnlyList<PtBlockedSlotDto>>> ListBlockedSlots(
        [FromQuery] Guid? ptId,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken ct)
    {
        var (resolvedPtId, _, _) = ResolveTargetPt(ptId);
        var result = await availabilityService.ListBlockedSlotsAsync(resolvedPtId, from, to, ct);
        return Ok(result);
    }

    /// <summary>
    /// PT thêm khung giờ bận đột xuất; Admin truyền ptId.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("pt/blocked-slots")]
    public async Task<ActionResult<PtBlockedSlotDto>> AddBlockedSlot(
        [FromQuery] Guid? ptId,
        [FromBody] CreateBlockedSlotRequest request,
        CancellationToken ct)
    {
        var (resolvedPtId, actorId, actorRole) = ResolveTargetPt(ptId);
        var result = await availabilityService.AddBlockedSlotAsync(
            resolvedPtId,
            request,
            actorId,
            actorRole,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// PT xóa khung giờ bận đột xuất; Admin truyền ptId.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpDelete("pt/blocked-slots/{id:guid}")]
    public async Task<IActionResult> DeleteBlockedSlot(
        Guid id,
        [FromQuery] Guid? ptId,
        CancellationToken ct)
    {
        var (resolvedPtId, actorId, actorRole) = ResolveTargetPt(ptId);
        await availabilityService.DeleteBlockedSlotAsync(
            resolvedPtId,
            id,
            actorId,
            actorRole,
            GetIpAddress(),
            ct);
        return NoContent();
    }

    /// <summary>
    /// Tra cứu các khung giờ 120 phút còn trống của một PT đang hoạt động (tối đa 14 ngày).
    /// </summary>
    [HttpGet("pts/{ptId:guid}/free-slots")]
    public async Task<ActionResult<PtFreeSlotsResponse>> GetFreeSlots(
        Guid ptId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken ct)
    {
        var fromDate = from ?? VietnamTime.Today;
        var toDate = to ?? fromDate.AddDays(Math.Min(6, BookingSlotRules.MaxFreeSlotRangeDays - 1));
        var result = await availabilityService.GetFreeSlotsAsync(ptId, fromDate, toDate, ct);
        return Ok(result);
    }

    private (Guid PtId, Guid ActorId, string ActorRole) ResolveTargetPt(Guid? requestedPtId)
    {
        var actorId = GetCurrentUserId();
        var isAdmin = User.IsInRole(nameof(UserRole.Admin));
        var actorRole = isAdmin ? nameof(UserRole.Admin) : nameof(UserRole.PT);

        if (isAdmin)
        {
            if (!requestedPtId.HasValue || requestedPtId.Value == Guid.Empty)
            {
                throw new DomainException(
                    "PT_ID_REQUIRED",
                    "Quản trị viên cần truyền mã huấn luyện viên (ptId).",
                    400);
            }

            return (requestedPtId.Value, actorId, actorRole);
        }

        if (requestedPtId.HasValue && requestedPtId.Value != Guid.Empty && requestedPtId.Value != actorId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Huấn luyện viên chỉ được phép quản lý lịch làm việc của chính mình.",
                403);
        }

        return (actorId, actorId, actorRole);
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

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

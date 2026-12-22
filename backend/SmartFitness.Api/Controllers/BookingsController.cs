using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Booking;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/bookings")]
[Authorize]
public sealed class BookingsController(IPtBookingService bookingService) : ControllerBase
{
    /// <summary>
    /// Hội viên đặt lịch tập PT cố định 120 phút (BR-15, BR-16, BR-36).
    /// Tạm giữ 1 buổi từ gói PT còn khả dụng và lưu đơn giá PT snapshot tại thời điểm đặt.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost]
    public async Task<ActionResult<PtBookingDto>> CreateBooking(
        [FromBody] CreateBookingRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await bookingService.CreateBookingAsync(memberId, request, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// Danh sách lịch tập PT: Hội viên xem của mình, PT xem của mình, Admin xem tất cả.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PtBookingDto>>> ListBookings(
        [FromQuery] string? status,
        [FromQuery] Guid? ptId,
        [FromQuery] Guid? memberId,
        CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var role = ResolveViewerRole();
        var result = await bookingService.ListBookingsAsync(userId, role, status, ptId, memberId, ct);
        return Ok(result);
    }

    /// <summary>
    /// PT phụ trách duyệt lịch đặt đang chờ duyệt (Pending -> Approved).
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("{id:guid}/approve")]
    public async Task<ActionResult<PtBookingDto>> ApproveBooking(Guid id, CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var result = await bookingService.ApproveBookingAsync(actorId, id, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// PT phụ trách từ chối lịch đặt đang chờ duyệt (Pending -> Rejected) và hoàn lại buổi tạm giữ.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("{id:guid}/reject")]
    public async Task<ActionResult<PtBookingDto>> RejectBooking(
        Guid id,
        [FromBody] RejectBookingRequest? request,
        CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var result = await bookingService.RejectBookingAsync(actorId, id, request?.Reason, GetIpAddress(), ct);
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

    private string ResolveViewerRole()
    {
        if (User.IsInRole(nameof(UserRole.Admin)))
        {
            return nameof(UserRole.Admin);
        }

        if (User.IsInRole(nameof(UserRole.PT)))
        {
            return nameof(UserRole.PT);
        }

        if (User.IsInRole(nameof(UserRole.Member)))
        {
            return nameof(UserRole.Member);
        }

        return User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
    }

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

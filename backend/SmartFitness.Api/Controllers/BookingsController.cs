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

    /// <summary>
    /// Hủy lịch tập PT theo quy tắc 3 giờ (BR-17): Hội viên hủy &lt; 3 giờ sẽ chuyển LateCancelled và trừ 1 buổi.
    /// </summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<PtBookingDto>> CancelBooking(
        Guid id,
        [FromBody] CancelBookingRequest? request,
        CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var role = ResolveActorRole();
        var result = await bookingService.CancelAsync(actorId, role, id, request?.Reason, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Hội viên đổi lịch tập PT (chỉ khi trước giờ bắt đầu tối thiểu 3 giờ, BR-17, BR-36).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("{id:guid}/reschedule")]
    public async Task<ActionResult<PtBookingDto>> RescheduleBooking(
        Guid id,
        [FromBody] RescheduleBookingRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await bookingService.RescheduleAsync(memberId, id, request.NewStartAt, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// PT báo hội viên vắng mặt sau 15 phút kể từ giờ bắt đầu (BR-18).
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("{id:guid}/report-member-noshow")]
    public async Task<ActionResult<PtBookingDto>> ReportMemberNoShow(
        Guid id,
        [FromBody] BookingNoteRequest? request,
        CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var result = await bookingService.ReportMemberNoShowAsync(actorId, id, request?.Note, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// PT báo hoàn thành buổi tập trong vòng 24 giờ sau EndAt (BR-19).
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("{id:guid}/pt-complete")]
    public async Task<ActionResult<PtBookingDto>> PtComplete(
        Guid id,
        [FromBody] BookingNoteRequest? request,
        CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var result = await bookingService.PtCompleteAsync(actorId, id, request?.Note, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Hội viên xác nhận hoàn thành buổi tập (BR-19).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpPost("{id:guid}/member-confirm")]
    public async Task<ActionResult<PtBookingDto>> MemberConfirm(
        Guid id,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await bookingService.MemberConfirmAsync(memberId, id, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Hội viên khiếu nại trạng thái chờ xác nhận hoặc hội viên vắng mặt trong vòng 24 giờ (BR-18, BR-19).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpPost("{id:guid}/dispute")]
    public async Task<ActionResult<PtBookingDto>> Dispute(
        Guid id,
        [FromBody] DisputeBookingRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await bookingService.DisputeAsync(memberId, id, request.Reason, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Hội viên báo PT vắng mặt sau 15 phút kể từ giờ bắt đầu (BR-18).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpPost("{id:guid}/report-pt-noshow")]
    public async Task<ActionResult<PtBookingDto>> ReportPtNoShow(
        Guid id,
        [FromBody] DisputeBookingRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await bookingService.ReportPtNoShowAsync(memberId, id, request.Reason, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Quản trị viên phân xử khiếu nại hoặc báo cáo PT vắng mặt (BR-18, BR-19, BR-35).
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPost("{id:guid}/admin-resolve")]
    public async Task<ActionResult<PtBookingDto>> AdminResolve(
        Guid id,
        [FromBody] AdminResolveBookingRequest request,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await bookingService.AdminResolveAsync(adminId, id, request, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Quản trị viên xem danh sách các buổi tập đang khiếu nại hoặc chờ xử lý PT vắng mặt.
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpGet("/api/v1/admin/bookings/disputes")]
    public async Task<ActionResult<IReadOnlyList<PtBookingDto>>> ListDisputedBookings(CancellationToken ct)
    {
        var result = await bookingService.ListDisputedBookingsAsync(ct);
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

    private UserRole ResolveActorRole()
    {
        if (User.IsInRole(nameof(UserRole.Admin)))
        {
            return UserRole.Admin;
        }

        if (User.IsInRole(nameof(UserRole.PT)))
        {
            return UserRole.PT;
        }

        if (User.IsInRole(nameof(UserRole.Member)))
        {
            return UserRole.Member;
        }

        if (User.IsInRole(nameof(UserRole.Staff)))
        {
            return UserRole.Staff;
        }

        var roleClaim = User.FindFirstValue(ClaimTypes.Role);
        if (Enum.TryParse<UserRole>(roleClaim, ignoreCase: true, out var parsed))
        {
            return parsed;
        }

        throw new DomainException("FORBIDDEN", "Bạn không có quyền thực hiện thao tác này.", 403);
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

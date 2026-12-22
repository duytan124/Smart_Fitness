using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Checkin;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class CheckinController(ICheckinService checkinService) : ControllerBase
{
    /// <summary>
    /// Cấp mã QR động dùng một lần (TTL mặc định 45 giây) và mã ngắn dự phòng cho hội viên đang có gói HV hoạt động (BR-13, BR-36).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("checkin/qr-token")]
    public async Task<ActionResult<QrTokenResponse>> GenerateQrToken(CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await checkinService.GenerateMemberQrAsync(memberId, ct);
        return Ok(result);
    }

    /// <summary>
    /// Lễ tân/Admin xác thực mã QR động hoặc mã ngắn check-in. Trả kết quả có cấu trúc Allowed=true/false thay vì ném lỗi 500.
    /// </summary>
    [Authorize(Policy = "StaffOrAdmin")]
    [HttpPost("checkin/qr/verify")]
    public async Task<ActionResult<CheckinVerifyResult>> VerifyQrCheckin(
        [FromBody] VerifyQrCheckinRequest request,
        CancellationToken ct)
    {
        var staffId = GetCurrentUserId();
        var result = await checkinService.VerifyQrCheckinAsync(
            staffId,
            request?.TokenOrCode ?? string.Empty,
            ct,
            GetIpAddress());
        return Ok(result);
    }

    /// <summary>
    /// Tra cứu nhật ký check-in tại quầy lễ tân (lọc tùy chọn theo ngày Việt Nam và hội viên).
    /// </summary>
    [Authorize(Policy = "StaffOrAdmin")]
    [HttpGet("checkin/logs")]
    public async Task<ActionResult<PagedResult<CheckinLogDto>>> ListCheckinLogs(
        [FromQuery] DateOnly? date,
        [FromQuery] Guid? memberId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await checkinService.ListCheckinLogsAsync(date, memberId, page, pageSize, ct);
        return Ok(result);
    }

    /// <summary>
    /// Hội viên xem lịch sử check-in của chính mình.
    /// Cố ý không gắn [RequireActiveMembership] để hội viên hết hạn/bảo lưu vẫn tra cứu được lịch sử (BR-36).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/checkins")]
    public async Task<ActionResult<PagedResult<CheckinLogDto>>> ListMyCheckins(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentUserId();
        var result = await checkinService.ListMemberCheckinsAsync(memberId, page, pageSize, ct);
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

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

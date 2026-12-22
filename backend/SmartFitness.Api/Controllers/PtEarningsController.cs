using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Payroll;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/pt")]
[Authorize(Policy = "PtOrAdmin")]
public sealed class PtEarningsController(
    IPayrollService payrollService,
    IPtViolationService violationService) : ControllerBase
{
    /// <summary>
    /// PT xem bảng thu nhập chi tiết của chính mình theo tháng; Admin có thể truyền ptId để xem thay.
    /// </summary>
    [HttpGet("earnings")]
    public async Task<ActionResult<IReadOnlyList<PayrollPeriodDto>>> GetEarnings(
        [FromQuery] string? yearMonth,
        [FromQuery] Guid? ptId,
        CancellationToken ct)
    {
        var targetPtId = ResolveScopedPtId(ptId);
        var result = await payrollService.ListPayrollPeriodsAsync(yearMonth, targetPtId, ct);
        return Ok(result);
    }

    /// <summary>
    /// PT xem sổ vi phạm và điểm phạt của chính mình theo tháng; Admin có thể truyền ptId để xem thay.
    /// </summary>
    [HttpGet("violations")]
    public async Task<ActionResult<PtViolationListResponse>> ListOwnViolations(
        [FromQuery] string? yearMonth,
        [FromQuery] Guid? ptId,
        CancellationToken ct)
    {
        var targetPtId = ResolveScopedPtId(ptId);
        var result = await violationService.ListViolationsAsync(targetPtId, yearMonth, ct);
        return Ok(result);
    }

    /// <summary>
    /// PT gửi giải trình vi phạm trong thời hạn 24 giờ kể từ lúc ghi nhận (BR-22).
    /// </summary>
    [HttpPost("violations/{id:guid}/explain")]
    public async Task<ActionResult<PtViolationDto>> ExplainViolation(
        Guid id,
        [FromBody] ExplainViolationRequest request,
        CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();
        var result = await violationService.SubmitExplanationAsync(
            currentUserId,
            id,
            request.Explanation,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    private Guid ResolveScopedPtId(Guid? requestedPtId)
    {
        var currentUserId = GetCurrentUserId();
        if (User.IsInRole(nameof(UserRole.Admin)))
        {
            return requestedPtId.HasValue && requestedPtId.Value != Guid.Empty
                ? requestedPtId.Value
                : currentUserId;
        }

        if (requestedPtId.HasValue && requestedPtId.Value != Guid.Empty && requestedPtId.Value != currentUserId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Huấn luyện viên chỉ được phép xem dữ liệu thu nhập và vi phạm của chính mình.",
                403);
        }

        return currentUserId;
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

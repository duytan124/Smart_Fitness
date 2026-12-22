using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Payroll;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminPayrollController(
    IPayrollService payrollService,
    IPtViolationService violationService) : ControllerBase
{
    /// <summary>
    /// Tính / làm mới bảng lương nháp cho toàn bộ PT trong kỳ YYYY-MM (kỳ đã chốt sẽ được giữ nguyên).
    /// </summary>
    [HttpPost("payroll/generate")]
    public async Task<ActionResult<IReadOnlyList<PayrollPeriodDto>>> GeneratePayroll(
        [FromBody] GeneratePayrollRequest request,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await payrollService.GenerateMonthlyPayrollAsync(
            request.YearMonth,
            adminId,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Danh sách bảng lương PT theo kỳ tháng (tùy chọn lọc theo yearMonth và ptId).
    /// </summary>
    [HttpGet("payroll")]
    public async Task<ActionResult<IReadOnlyList<PayrollPeriodDto>>> ListPayroll(
        [FromQuery] string? yearMonth,
        [FromQuery] Guid? ptId,
        CancellationToken ct)
    {
        var result = await payrollService.ListPayrollPeriodsAsync(yearMonth, ptId, ct);
        return Ok(result);
    }

    /// <summary>
    /// Chốt kỳ lương PT (sau khi chốt, kỳ lương bất biến và không thể ghi đè theo BR-21).
    /// </summary>
    [HttpPost("payroll/{id:guid}/lock")]
    public async Task<ActionResult<PayrollPeriodDto>> LockPayrollPeriod(
        Guid id,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await payrollService.LockPayrollPeriodAsync(id, adminId, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Ghi dòng điều chỉnh bù trừ vào kỳ lương chưa chốt (chặn 409 nếu kỳ đích đã chốt).
    /// </summary>
    [HttpPost("payroll/adjustments")]
    public async Task<ActionResult<PayrollPeriodDto>> AddAdjustment(
        [FromBody] AddAdjustmentRequest request,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await payrollService.AddCarryoverAdjustmentAsync(
            request,
            adminId,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// Tra cứu sổ vi phạm huấn luyện viên kèm tổng điểm đang hiệu lực và mức cảnh báo (TBD-07).
    /// </summary>
    [HttpGet("violations")]
    public async Task<ActionResult<PtViolationListResponse>> ListViolations(
        [FromQuery] Guid? ptId,
        [FromQuery] string? yearMonth,
        CancellationToken ct)
    {
        var result = await violationService.ListViolationsAsync(ptId, yearMonth, ct);
        return Ok(result);
    }

    /// <summary>
    /// Quản trị viên miễn trừ một vi phạm PT (bắt buộc nhập lý do và ghi nhật ký kiểm toán).
    /// </summary>
    [HttpPost("violations/{id:guid}/waive")]
    public async Task<ActionResult<PtViolationDto>> WaiveViolation(
        Guid id,
        [FromBody] WaiveViolationRequest request,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await violationService.WaiveViolationAsync(
            adminId,
            id,
            request.WaiveReason,
            GetIpAddress(),
            ct);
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

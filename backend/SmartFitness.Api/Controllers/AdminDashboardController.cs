using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Admin;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminDashboardController(
    IAdminDashboardService dashboardService,
    IChurnService churnService) : ControllerBase
{
    /// <summary>
    /// Lấy các chỉ số KPI tổng quan quản trị (doanh thu thực thu Paid, giờ cao điểm 05–22h, tỷ lệ gia hạn, phân bố nguy cơ bỏ tập).
    /// </summary>
    [HttpGet("dashboard/kpi")]
    public async Task<ActionResult<AdminDashboardKpiDto>> GetKpi(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken ct)
    {
        var (resolvedFrom, resolvedTo) = ResolveDefaultRange(from, to);
        var result = await dashboardService.GetKpiAsync(resolvedFrom, resolvedTo, ct);
        return Ok(result);
    }

    /// <summary>
    /// Xuất báo cáo quản trị định dạng Excel (.xlsx) hoặc CSV (.csv UTF-8 BOM), chỉ dành cho Quản trị viên (BR-28).
    /// </summary>
    [HttpGet("reports/export")]
    public async Task<IActionResult> ExportReport(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string format = "xlsx",
        CancellationToken ct = default)
    {
        var (resolvedFrom, resolvedTo) = ResolveDefaultRange(from, to);
        var adminId = GetCurrentUserId();
        var result = await dashboardService.ExportReportAsync(
            resolvedFrom,
            resolvedTo,
            format,
            adminId,
            GetIpAddress(),
            ct);

        return File(result.Content, result.ContentType, result.FileName);
    }

    /// <summary>
    /// Chạy đánh giá nguy cơ bỏ tập dạng Rule-based cho toàn bộ hội viên còn hạn gói HV (idempotent theo ngày).
    /// </summary>
    [HttpPost("churn/run")]
    public async Task<ActionResult<ChurnRunResultDto>> RunChurnAssessment(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ChurnRunRequest? request,
        CancellationToken ct)
    {
        var result = await churnService.RunDailyRuleAssessmentAsync(request?.Date, ct);
        return Ok(result);
    }

    /// <summary>
    /// Danh sách hội viên có đánh giá nguy cơ bỏ tập (ẩn danh mặc định dạng HV-XXXXXX theo BR-29).
    /// </summary>
    [HttpGet("churn/risks")]
    public async Task<ActionResult<ChurnRiskListResponseDto>> ListChurnRisks(
        [FromQuery] DateOnly? date,
        CancellationToken ct)
    {
        var result = await churnService.ListRisksAsync(date, ct);
        return Ok(result);
    }

    /// <summary>
    /// Xem chi tiết định danh một hồ sơ nguy cơ bỏ tập (bắt buộc ghi audit CHURN_DETAIL_VIEWED theo BR-29).
    /// </summary>
    [HttpGet("churn/risks/{id:guid}")]
    public async Task<ActionResult<ChurnRiskDetailDto>> GetChurnRiskDetail(
        Guid id,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await churnService.GetRiskDetailAsync(id, adminId, GetIpAddress(), ct);
        return Ok(result);
    }

    /// <summary>
    /// Phê duyệt và gửi thông báo giữ chân hội viên (giới hạn tối đa 1 thông báo / 7 ngày).
    /// </summary>
    [HttpPost("churn/{id:guid}/approve-notify")]
    public async Task<ActionResult<ApproveRetentionResponseDto>> ApproveAndNotify(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApproveRetentionRequest? request,
        CancellationToken ct)
    {
        var adminId = GetCurrentUserId();
        var result = await churnService.ApproveAndNotifyRetentionAsync(
            id,
            adminId,
            request?.CustomMessage,
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Kiểm tra điều kiện Gate ML (LightGBM) theo TBD-05 bằng số liệu thực từ CSDL (không ngụy tạo chỉ số).
    /// </summary>
    [HttpGet("churn/ml-gate")]
    public async Task<ActionResult<ChurnMlGateStatusDto>> GetMlGateStatus(CancellationToken ct)
    {
        var result = await churnService.GetMlGateStatusAsync(ct);
        return Ok(result);
    }

    private static (DateOnly From, DateOnly To) ResolveDefaultRange(DateOnly? from, DateOnly? to)
    {
        var resolvedTo = to ?? VietnamTime.Today;
        var resolvedFrom = from ?? resolvedTo.AddDays(-29);
        return (resolvedFrom, resolvedTo);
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

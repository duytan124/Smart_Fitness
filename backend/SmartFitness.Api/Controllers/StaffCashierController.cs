using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize(Policy = "StaffOrAdmin")]
public sealed class StaffCashierController(
    ICashPaymentService cashPaymentService,
    IMemberAccountService memberAccountService) : ControllerBase
{
    /// <summary>
    /// Lập phiếu thu tiền mặt tại quầy lễ tân, gắn với nhân viên thu và kích hoạt gói ngay lập tức (BR-32).
    /// </summary>
    [HttpPost("payments/cash")]
    public async Task<ActionResult<CashPaymentResponse>> RecordCashPayment(
        [FromBody] CashPaymentRequest request,
        CancellationToken ct)
    {
        var staffId = GetCurrentActorId();
        var result = await cashPaymentService.RecordCashPaymentAsync(
            staffId,
            request,
            ct,
            GetIpAddress());
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// Đối soát phiếu thu tiền mặt theo ngày Việt Nam (Asia/Ho_Chi_Minh), tùy chọn lọc theo nhân viên thu.
    /// </summary>
    [HttpGet("staff/reconciliation")]
    public async Task<ActionResult<DailyReconciliationDto>> GetDailyReconciliation(
        [FromQuery] DateOnly? date,
        [FromQuery] Guid? staffId,
        CancellationToken ct)
    {
        var targetDate = date ?? VietnamTime.Today;
        var result = await cashPaymentService.GetDailyReconciliationAsync(targetDate, staffId, ct);
        return Ok(result);
    }

    /// <summary>
    /// Tra cứu nhanh hội viên phục vụ quầy thu tiền mặt và xử lý bảo lưu (chỉ trả trường không nhạy cảm).
    /// </summary>
    [HttpGet("staff/members")]
    public async Task<ActionResult<PagedResult<StaffMemberLookupDto>>> SearchMembers(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var paged = await memberAccountService.ListMembersAsync(search, isLocked: null, page, pageSize, ct);
        var items = paged.Items
            .Select(m => new StaffMemberLookupDto(m.Id, m.FullName, m.Email, m.Phone, m.IsLocked))
            .ToList();

        return Ok(new PagedResult<StaffMemberLookupDto>(items, paged.TotalCount, paged.Page, paged.PageSize));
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

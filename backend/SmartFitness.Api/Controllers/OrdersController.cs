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
public sealed class OrdersController(
    IOrderPaymentService orderPaymentService,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    /// <summary>
    /// Tạo hóa đơn thanh toán VNPay cho gói hội viên hoặc gói PT.
    /// Cố ý không gắn [RequireActiveMembership] để hội viên hết hạn/bảo lưu vẫn gia hạn được (BR-36).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpPost("orders")]
    public async Task<ActionResult<CreateOrderResponse>> CreateOrder(
        [FromBody] CreateOrderRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var clientIp = GetClientIp();
        var requestOrigin = ResolveRequestOrigin();
        var response = await orderPaymentService.CreateVnPayOrderAsync(
            memberId,
            request,
            clientIp,
            allowMockGateway: hostEnvironment.IsDevelopment(),
            requestOrigin: requestOrigin,
            ct: ct);
        return StatusCode(StatusCodes.Status201Created, response);
    }

    private string? ResolveRequestOrigin()
    {
        var origin = Request.Headers.Origin.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(origin))
        {
            return origin;
        }

        var referer = Request.Headers.Referer.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var uri))
        {
            return $"{uri.Scheme}://{uri.Authority}";
        }

        return null;
    }

    [HttpGet("orders/{orderId:guid}")]
    public async Task<ActionResult<InvoiceDto>> GetOrder(
        Guid orderId,
        CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var role = User.FindFirstValue(ClaimTypes.Role);
        var isAdminOrStaff =
            string.Equals(role, nameof(UserRole.Admin), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role, nameof(UserRole.Staff), StringComparison.OrdinalIgnoreCase);

        var invoice = await orderPaymentService.GetOrderAsync(orderId, userId, isAdminOrStaff, ct);
        return Ok(invoice);
    }

    /// <summary>
    /// Xem lịch sử hóa đơn của chính hội viên (BR-36: không chặn hội viên hết hạn/bảo lưu).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/invoices")]
    public async Task<ActionResult<IReadOnlyList<InvoiceDto>>> ListMyInvoices(CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var invoices = await orderPaymentService.ListMemberInvoicesAsync(memberId, ct);
        return Ok(invoices);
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

    private string GetClientIp()
    {
        var remoteIp = HttpContext.Connection.RemoteIpAddress;
        if (remoteIp is null || System.Net.IPAddress.IsLoopback(remoteIp))
        {
            return "127.0.0.1";
        }

        return remoteIp.IsIPv4MappedToIPv6
            ? remoteIp.MapToIPv4().ToString()
            : remoteIp.ToString();
    }
}

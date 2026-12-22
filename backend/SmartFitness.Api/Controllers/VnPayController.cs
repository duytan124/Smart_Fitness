using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/payments/vnpay")]
[AllowAnonymous]
public sealed class VnPayController(IOrderPaymentService orderPaymentService) : ControllerBase
{
    /// <summary>
    /// Return URL từ trình duyệt: CHỈ HIỂN THỊ trạng thái hiện tại trong CSDL, KHÔNG kích hoạt gói (BR-11).
    /// </summary>
    [HttpGet("return")]
    public async Task<ActionResult<VnPayReturnResultDto>> Return(CancellationToken ct)
    {
        var queryParams = ExtractQueryParams();
        var result = await orderPaymentService.ProcessVnPayReturnAsync(queryParams, ct);
        return Ok(result);
    }

    /// <summary>
    /// Webhook IPN (GET): xác thực HMAC-SHA512 và kích hoạt gói idempotent trong transaction (BR-11).
    /// </summary>
    [HttpGet("ipn")]
    public async Task<ActionResult<VnPayIpnResponse>> IpnGet(CancellationToken ct)
    {
        var queryParams = ExtractQueryParams();
        var response = await orderPaymentService.ProcessVnPayIpnAsync(queryParams, GetClientIp(), ct);
        return Ok(response);
    }

    /// <summary>
    /// Webhook IPN (POST): hỗ trợ cả query string và form body theo cấu hình VNPay.
    /// </summary>
    [HttpPost("ipn")]
    public async Task<ActionResult<VnPayIpnResponse>> IpnPost(CancellationToken ct)
    {
        var parameters = ExtractQueryParams();
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(ct);
            foreach (var kvp in form)
            {
                if (!parameters.ContainsKey(kvp.Key))
                {
                    parameters[kvp.Key] = kvp.Value.ToString();
                }
            }
        }

        var response = await orderPaymentService.ProcessVnPayIpnAsync(parameters, GetClientIp(), ct);
        return Ok(response);
    }

    private Dictionary<string, string> ExtractQueryParams()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kvp in Request.Query)
        {
            result[kvp.Key] = kvp.Value.ToString();
        }

        return result;
    }

    private string? GetClientIp() =>
        HttpContext.Connection.RemoteIpAddress?.ToString();
}

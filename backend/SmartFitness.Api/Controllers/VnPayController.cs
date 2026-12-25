using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/payments/vnpay")]
[AllowAnonymous]
public sealed class VnPayController(
    IOrderPaymentService orderPaymentService,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    /// <summary>
    /// Return URL từ trình duyệt: CHỈ HIỂN THỊ trạng thái hiện tại trong CSDL, KHÔNG kích hoạt gói (BR-11).
    /// </summary>
    [HttpGet("return")]
    public async Task<ActionResult<VnPayReturnResultDto>> Return(CancellationToken ct)
    {
        var queryParams = ExtractQueryParams();
        var result = await orderPaymentService.ProcessVnPayReturnAsync(
            queryParams,
            allowSandboxFallback: hostEnvironment.IsDevelopment(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Chủ động đối soát Server-to-Server (QueryDR) với VNPay từ tham số đã ký trên Return URL.
    /// </summary>
    [HttpPost("sync")]
    public async Task<ActionResult<VnPayReturnResultDto>> SyncFromReturn(
        [FromBody] Dictionary<string, string>? bodyParams,
        CancellationToken ct)
    {
        var parameters = MergeParams(bodyParams);
        var result = await orderPaymentService.SyncVnPayOrderFromReturnAsync(
            parameters,
            allowSandboxFallback: hostEnvironment.IsDevelopment(),
            GetClientIp(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Chỉ khả dụng ở môi trường Development/Sandbox khi tunnel IPN không kết nối được localhost:
    /// xác nhận bằng chính chữ ký HMAC-SHA512 của VNPay.
    /// </summary>
    [HttpPost("sandbox-confirm")]
    public async Task<ActionResult<VnPayReturnResultDto>> ConfirmSandbox(
        [FromBody] Dictionary<string, string>? bodyParams,
        CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment())
        {
            return NotFound();
        }

        var parameters = MergeParams(bodyParams);
        var result = await orderPaymentService.ConfirmSandboxOrderFromSignedReturnAsync(
            parameters,
            isDevelopment: true,
            GetClientIp(),
            ct);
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

    private Dictionary<string, string> MergeParams(IDictionary<string, string>? bodyParams)
    {
        var merged = ExtractQueryParams();
        if (bodyParams is not null)
        {
            foreach (var kvp in bodyParams)
            {
                if (!string.IsNullOrEmpty(kvp.Key) && !merged.ContainsKey(kvp.Key))
                {
                    merged[kvp.Key] = kvp.Value ?? string.Empty;
                }
            }
        }

        return merged;
    }

    private string? GetClientIp() =>
        HttpContext.Connection.RemoteIpAddress?.ToString();
}

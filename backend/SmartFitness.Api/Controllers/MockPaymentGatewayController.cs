using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.DTOs.Billing;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/payments/mock")]
[AllowAnonymous]
public sealed class MockPaymentGatewayController(
    IMockPaymentGatewayService mockGatewayService,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    [HttpGet("session")]
    public async Task<ActionResult<MockPaymentSessionDto>> GetSession(CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment())
        {
            return NotFound();
        }

        var queryParams = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kvp in Request.Query)
        {
            queryParams[kvp.Key] = kvp.Value.ToString();
        }

        var session = await mockGatewayService.GetSessionAsync(queryParams, ct);
        return Ok(session);
    }

    [HttpPost("complete")]
    public async Task<ActionResult<CompleteMockPaymentResponse>> Complete(
        [FromBody] CompleteMockPaymentRequest request,
        CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment())
        {
            return NotFound();
        }

        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await mockGatewayService.CompletePaymentAsync(request, clientIp, ct);
        return Ok(result);
    }
}

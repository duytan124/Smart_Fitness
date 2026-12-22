using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;

namespace SmartFitness.Api.Controllers;

[ApiController]
public sealed class HealthController : ControllerBase
{
    [HttpGet("/health")]
    [AllowAnonymous]
    public IActionResult GetHealth()
    {
        return Ok(new
        {
            status = "ok",
            service = "backend-api",
            timezone = VietnamTime.TimeZoneId,
            timestamp = VietnamTime.Now
        });
    }

    [HttpGet("/api/v1/system/gating-probe")]
    [Authorize(Roles = "Member,Admin,Staff,PT")]
    [RequireActiveMembership]
    public IActionResult GatingProbe()
    {
        return Ok(new
        {
            ok = true,
            message = "Truy cập hợp lệ"
        });
    }
}

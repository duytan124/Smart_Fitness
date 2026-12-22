using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/admin/staff")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminStaffController(IStaffPtService staffPtService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<StaffSummaryDto>>> ListStaff(
        [FromQuery] string? search,
        [FromQuery] bool? isActive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await staffPtService.ListStaffAsync(search, isActive, page, pageSize, ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult<StaffSummaryDto>> CreateStaff(
        [FromBody] CreateStaffRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var created = await staffPtService.CreateStaffAsync(request, actorId, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<StaffSummaryDto>> UpdateStaff(
        Guid id,
        [FromBody] UpdateStaffRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await staffPtService.UpdateStaffAsync(id, request, actorId, GetIpAddress(), ct);
        return Ok(updated);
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

    private string? GetIpAddress() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

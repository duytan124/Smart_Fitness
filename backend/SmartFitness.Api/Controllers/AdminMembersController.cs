using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Auth;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/admin/members")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminMembersController(IMemberAccountService memberAccountService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<MemberSummaryDto>>> ListMembers(
        [FromQuery] string? search,
        [FromQuery] bool? isLocked,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await memberAccountService.ListMembersAsync(search, isLocked, page, pageSize, ct);
        return Ok(result);
    }

    [HttpPost("{id:guid}/lock")]
    public async Task<ActionResult<MemberSummaryDto>> LockMember(
        Guid id,
        [FromBody] LockMemberRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var result = await memberAccountService.LockAsync(id, request.Reason, actorId, GetIpAddress(), ct);
        return Ok(result);
    }

    [HttpPost("{id:guid}/unlock")]
    public async Task<ActionResult<MemberSummaryDto>> UnlockMember(
        Guid id,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var result = await memberAccountService.UnlockAsync(id, actorId, GetIpAddress(), ct);
        return Ok(result);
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

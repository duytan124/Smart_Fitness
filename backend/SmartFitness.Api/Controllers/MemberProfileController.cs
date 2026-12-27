using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class MemberProfileController(
    IMemberProfileService memberProfileService,
    IMemberAccessGuard memberAccessGuard) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("catalog/injuries")]
    public ActionResult<IReadOnlyList<InjuryCatalogItemDto>> GetInjuryCatalog()
    {
        var items = InjuryCatalog.All
            .Select(item => new InjuryCatalogItemDto(item.Code, item.LabelVi, item.DescriptionVi))
            .ToList();

        return Ok(items);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/profile")]
    public async Task<ActionResult<MemberProfileDto>> GetMyProfile(CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await memberProfileService.GetProfileAsync(memberId, ct);
        return Ok(result);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpPatch("member/profile")]
    public async Task<ActionResult<MemberProfileDto>> UpdateMyProfile(
        [FromBody] UpdateMemberProfileRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await memberProfileService.UpdateProfileAsync(
            memberId,
            request,
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            ipAddress: GetIpAddress(),
            ct: ct);
        return Ok(result);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/body-measurements")]
    public async Task<ActionResult<IReadOnlyList<BodyMeasurementDto>>> ListMyBodyMeasurements(
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await memberProfileService.ListBodyMeasurementsAsync(memberId, ct);
        return Ok(result);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpPost("member/body-measurements")]
    public async Task<ActionResult<BodyMeasurementDto>> AddMyBodyMeasurement(
        [FromBody] AddBodyMeasurementRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var created = await memberProfileService.AddBodyMeasurementAsync(
            memberId,
            request,
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            ipAddress: GetIpAddress(),
            ct: ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/injuries")]
    public async Task<ActionResult<IReadOnlyList<MemberInjuryDto>>> ListMyInjuries(
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var result = await memberProfileService.ListInjuriesAsync(memberId, ct);
        return Ok(result);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpPost("member/injuries")]
    public async Task<ActionResult<MemberInjuryDto>> AddMyInjury(
        [FromBody] AddInjuryRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var created = await memberProfileService.AddInjuryAsync(
            memberId,
            request,
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            ipAddress: GetIpAddress(),
            ct: ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpPatch("member/injuries/{injuryId:guid}")]
    public async Task<ActionResult<MemberInjuryDto>> UpdateMyInjury(
        Guid injuryId,
        [FromBody] UpdateInjuryRequest request,
        CancellationToken ct)
    {
        var memberId = GetCurrentUserId();
        var updated = await memberProfileService.UpdateInjuryAsync(
            memberId,
            injuryId,
            request,
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            ipAddress: GetIpAddress(),
            ct: ct);
        return Ok(updated);
    }

    [HttpGet("members/{memberId:guid}/profile")]
    public async Task<ActionResult<MemberProfileDto>> GetMemberProfile(
        Guid memberId,
        CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();
        var role = User.FindFirstValue(ClaimTypes.Role);

        // Thu hẹp quyền PT chỉ xem được hồ sơ hội viên được phân công hoặc đang phụ trách.
        var isAdmin = string.Equals(role, nameof(UserRole.Admin), StringComparison.OrdinalIgnoreCase);
        var isPt = string.Equals(role, nameof(UserRole.PT), StringComparison.OrdinalIgnoreCase);
        var isSelfMember = string.Equals(role, nameof(UserRole.Member), StringComparison.OrdinalIgnoreCase)
                           && currentUserId == memberId;

        if (!isAdmin && !isPt && !isSelfMember)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem hồ sơ hội viên này.",
                403);
        }

        if (isPt)
        {
            await memberAccessGuard.EnsurePtCanAccessMemberAsync(currentUserId, memberId, ct);
        }

        var result = await memberProfileService.GetProfileAsync(memberId, ct);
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

    private string? GetIpAddress() => HttpContext.Connection.RemoteIpAddress?.ToString();
}

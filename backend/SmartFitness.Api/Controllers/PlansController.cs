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
public sealed class PlansController(IPlanPromotionService planPromotionService) : ControllerBase
{
    [HttpGet("plans")]
    public async Task<ActionResult<IReadOnlyList<MembershipPlanDto>>> ListPlans(
        [FromQuery] bool includeDiscontinued = false,
        CancellationToken ct = default)
    {
        var allowDiscontinued = includeDiscontinued && IsAdmin();
        var items = await planPromotionService.ListMembershipPlansAsync(allowDiscontinued, ct);
        return Ok(items);
    }

    [HttpGet("pt-packages")]
    public async Task<ActionResult<IReadOnlyList<PtPackageDto>>> ListPtPackages(
        [FromQuery] bool includeDiscontinued = false,
        CancellationToken ct = default)
    {
        var allowDiscontinued = includeDiscontinued && IsAdmin();
        var items = await planPromotionService.ListPtPackagesAsync(allowDiscontinued, ct);
        return Ok(items);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/plans")]
    public async Task<ActionResult<MembershipPlanDto>> CreatePlan(
        [FromBody] CreateMembershipPlanRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var created = await planPromotionService.CreateMembershipPlanAsync(request, actorId, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPatch("admin/plans/{id:guid}")]
    public async Task<ActionResult<MembershipPlanDto>> UpdatePlan(
        Guid id,
        [FromBody] UpdateMembershipPlanRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await planPromotionService.UpdateMembershipPlanAsync(id, request, actorId, GetIpAddress(), ct);
        return Ok(updated);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/plans/{id:guid}/discontinue")]
    public async Task<ActionResult<MembershipPlanDto>> DiscontinuePlan(
        Guid id,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await planPromotionService.DiscontinueMembershipPlanAsync(id, actorId, GetIpAddress(), ct);
        return Ok(updated);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/pt-packages")]
    public async Task<ActionResult<PtPackageDto>> CreatePtPackage(
        [FromBody] CreatePtPackageRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var created = await planPromotionService.CreatePtPackageAsync(request, actorId, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPatch("admin/pt-packages/{id:guid}")]
    public async Task<ActionResult<PtPackageDto>> UpdatePtPackage(
        Guid id,
        [FromBody] UpdatePtPackageRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await planPromotionService.UpdatePtPackageAsync(id, request, actorId, GetIpAddress(), ct);
        return Ok(updated);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/pt-packages/{id:guid}/discontinue")]
    public async Task<ActionResult<PtPackageDto>> DiscontinuePtPackage(
        Guid id,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await planPromotionService.DiscontinuePtPackageAsync(id, actorId, GetIpAddress(), ct);
        return Ok(updated);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet("admin/promotions")]
    public async Task<ActionResult<IReadOnlyList<PromotionDto>>> ListPromotions(CancellationToken ct)
    {
        var items = await planPromotionService.ListPromotionsAsync(ct);
        return Ok(items);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/promotions")]
    public async Task<ActionResult<PromotionDto>> CreatePromotion(
        [FromBody] CreatePromotionRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var created = await planPromotionService.CreatePromotionAsync(request, actorId, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpPatch("admin/promotions/{id:guid}")]
    public async Task<ActionResult<PromotionDto>> UpdatePromotion(
        Guid id,
        [FromBody] UpdatePromotionRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await planPromotionService.UpdatePromotionAsync(id, request, actorId, GetIpAddress(), ct);
        return Ok(updated);
    }

    [HttpGet("promotions/active")]
    public async Task<ActionResult<IReadOnlyList<PromotionDto>>> ListActivePromotions(CancellationToken ct)
    {
        var role = User.FindFirstValue(ClaimTypes.Role);
        var memberId = string.Equals(role, nameof(UserRole.Member), StringComparison.OrdinalIgnoreCase)
            ? GetCurrentActorId()
            : (Guid?)null;
        var items = await planPromotionService.ListActivePromotionsAsync(memberId, ct);
        return Ok(items);
    }

    [Authorize(Policy = "MemberOnly")]
    [HttpGet("member/vouchers")]
    public async Task<ActionResult<IReadOnlyList<MemberVoucherDto>>> ListMyVouchers(CancellationToken ct)
    {
        var items = await planPromotionService.ListMemberVouchersAsync(GetCurrentActorId(), ct);
        return Ok(items);
    }

    [Authorize(Policy = "StaffOrAdmin")]
    [HttpGet("staff/members/{memberId:guid}/vouchers")]
    public async Task<ActionResult<IReadOnlyList<MemberVoucherDto>>> ListMemberVouchersForStaff(
        Guid memberId,
        CancellationToken ct)
    {
        var items = await planPromotionService.ListMemberVouchersAsync(memberId, ct);
        return Ok(items);
    }

    [HttpPost("promotions/preview")]
    public async Task<ActionResult<PromotionPreviewDto>> PreviewPromotion(
        [FromBody] PreviewPromotionRequest request,
        CancellationToken ct)
    {
        var role = User.FindFirstValue(ClaimTypes.Role);
        var effectiveRequest = string.Equals(role, nameof(UserRole.Member), StringComparison.OrdinalIgnoreCase)
            ? request with { MemberId = GetCurrentActorId() }
            : request;
        var preview = await planPromotionService.PreviewPromotionAsync(effectiveRequest, ct);
        return Ok(preview);
    }

    private bool IsAdmin() =>
        string.Equals(User.FindFirstValue(ClaimTypes.Role), nameof(UserRole.Admin), StringComparison.OrdinalIgnoreCase);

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

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class AiRoadmapController(IAiRoadmapService aiRoadmapService) : ControllerBase
{
    /// <summary>
    /// Tạo lộ trình tập luyện &amp; dinh dưỡng tham khảo bằng AI (tiền lọc chấn thương/thiết bị, hậu kiểm 100% ID, 0% PII, BR-05/BR-06/BR-37).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("ai/roadmap")]
    public async Task<ActionResult<AiRoadmapDto>> GenerateRoadmap(
        [FromBody] GenerateAiRoadmapRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var result = await aiRoadmapService.GenerateRoadmapAsync(
            memberId,
            request.DaysPerWeek,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// Lấy lộ trình AI gần nhất của hội viên hiện tại (trả 204 nếu chưa từng tạo).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpGet("ai/roadmap/latest")]
    public async Task<ActionResult<AiRoadmapDto>> GetLatestRoadmap(CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var result = await aiRoadmapService.GetLatestRoadmapAsync(memberId, ct);
        return result is null ? NoContent() : Ok(result);
    }

    /// <summary>
    /// Kiểm tra hạn mức tạo lộ trình AI còn lại trong ngày (tối đa 3 lượt/ngày/hội viên theo TBD-04).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpGet("ai/roadmap/quota")]
    public async Task<ActionResult<AiRoadmapQuotaDto>> GetQuota(CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var quota = await aiRoadmapService.GetTodayQuotaAsync(memberId, ct);
        return Ok(quota);
    }

    /// <summary>
    /// Xem lộ trình AI gần nhất của một hội viên (chỉ cho phép chính hội viên, PT hoặc Admin).
    /// </summary>
    [RequireActiveMembership]
    [HttpGet("members/{memberId:guid}/ai/roadmap/latest")]
    public async Task<ActionResult<AiRoadmapDto>> GetMemberLatestRoadmap(
        Guid memberId,
        CancellationToken ct = default)
    {
        var requesterId = GetCurrentActorId();
        var role = ResolveActorRole();
        var result = await aiRoadmapService.GetMemberLatestRoadmapAsync(
            memberId,
            requesterId,
            role,
            ct);
        return result is null ? NoContent() : Ok(result);
    }

    private Guid GetCurrentActorId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var userId)
            ? userId
            : throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
    }

    private UserRole ResolveActorRole()
    {
        if (User.IsInRole(nameof(UserRole.Admin))) return UserRole.Admin;
        if (User.IsInRole(nameof(UserRole.PT))) return UserRole.PT;
        if (User.IsInRole(nameof(UserRole.Member))) return UserRole.Member;
        if (User.IsInRole(nameof(UserRole.Staff))) return UserRole.Staff;

        var raw = User.FindFirstValue(ClaimTypes.Role);
        if (Enum.TryParse<UserRole>(raw, ignoreCase: true, out var role))
        {
            return role;
        }

        throw new DomainException("FORBIDDEN", "Bạn không có quyền thực hiện thao tác này.", 403);
    }

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

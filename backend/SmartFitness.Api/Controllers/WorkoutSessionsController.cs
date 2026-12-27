using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class WorkoutSessionsController(
    IWorkoutSessionService workoutSessionService,
    IMemberAccessGuard memberAccessGuard) : ControllerBase
{
    /// <summary>
    /// Bắt đầu một buổi tập mới cho hội viên (BR-34: tự tập không bị giới hạn 120 phút).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("workout-sessions")]
    public async Task<ActionResult<WorkoutSessionDto>> StartSession(
        [FromBody] StartWorkoutSessionRequest? request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var created = await workoutSessionService.StartSessionAsync(
            memberId,
            request ?? new StartWorkoutSessionRequest(null, null, null),
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Kết thúc buổi tập (thao tác lũy đẳng nếu đã kết thúc trước đó).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("workout-sessions/{id:guid}/finish")]
    public async Task<ActionResult<WorkoutSessionDto>> FinishSession(
        Guid id,
        [FromBody] FinishWorkoutSessionRequest? request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var updated = await workoutSessionService.FinishSessionAsync(
            memberId,
            id,
            request?.Note,
            GetIpAddress(),
            ct);
        return Ok(updated);
    }

    /// <summary>
    /// Khởi tạo đồng hồ nghỉ giữa hiệp neo theo thời gian máy chủ (endTimeUtc = serverNowUtc + restSeconds).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("workout-sessions/{id:guid}/rest-timer")]
    public async Task<ActionResult<RestTimerResponse>> StartRestTimer(
        Guid id,
        [FromBody] RestTimerRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var result = await workoutSessionService.StartRestTimerAsync(
            memberId,
            id,
            request.RestSeconds,
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Đồng bộ theo lô các hiệp tập/mức tạ từ IndexedDB ngoại tuyến (X-08, chống trùng theo clientUuid).
    /// Không tự động ghi đè khi xung đột trừ khi forceOverwrite = true.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("workout-sessions/{id:guid}/sets/sync")]
    public async Task<ActionResult<SyncWorkoutSetsResponse>> SyncSetsBatch(
        Guid id,
        [FromBody] SyncWorkoutSetsRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var result = await workoutSessionService.SyncSetsBatchAsync(
            memberId,
            id,
            request,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Xem chi tiết một buổi tập và các hiệp tập đã đồng bộ của chính hội viên.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [HttpGet("workout-sessions/{id:guid}")]
    public async Task<ActionResult<WorkoutSessionDto>> GetSessionById(
        Guid id,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var session = await workoutSessionService.GetSessionByIdAsync(memberId, id, ct);
        return Ok(session);
    }

    /// <summary>
    /// Gợi ý bài tập thay thế an toàn trong cùng nhóm cơ (BR-03, X-05): loại bỏ thiết bị không sẵn sàng
    /// và bài tập chống chỉ định với chấn thương đang hoạt động. Không thay đổi giáo án gốc.
    /// </summary>
    [HttpGet("exercises/{id:guid}/alternatives")]
    public async Task<ActionResult<SafeAlternativesResponse>> GetSafeAlternatives(
        Guid id,
        [FromQuery] Guid? memberId = null,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var role = ResolveActorRole();

        Guid targetMemberId;
        if (role == UserRole.Member)
        {
            if (memberId.HasValue && memberId.Value != actorId)
            {
                throw new DomainException(
                    "FORBIDDEN",
                    "Bạn không có quyền xem gợi ý thay thế theo hồ sơ chấn thương của hội viên khác.",
                    403);
            }

            targetMemberId = actorId;
        }
        else
        {
            targetMemberId = memberId ?? actorId;
            if (role == UserRole.PT && targetMemberId != actorId)
            {
                await memberAccessGuard.EnsurePtCanAccessMemberAsync(actorId, targetMemberId, ct);
            }
        }

        var result = await workoutSessionService.GetSafeAlternativesAsync(id, targetMemberId, ct);
        return Ok(result);
    }

    /// <summary>
    /// Xem tiến độ tập luyện, các buổi tập gần đây và chuỗi ngày tập Streak theo BR-14.
    /// Chỉ cho phép chính hội viên, PT hoặc Admin truy cập.
    /// </summary>
    [RequireActiveMembership]
    [HttpGet("members/{memberId:guid}/progress")]
    public async Task<ActionResult<MemberProgressResponse>> GetMemberProgress(
        Guid memberId,
        CancellationToken ct = default)
    {
        var requesterId = GetCurrentActorId();
        var role = ResolveActorRole();
        var result = await workoutSessionService.GetMemberProgressAsync(memberId, requesterId, role, ct);
        return Ok(result);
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

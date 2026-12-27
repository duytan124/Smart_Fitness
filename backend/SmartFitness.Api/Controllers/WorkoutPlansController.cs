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
public sealed class WorkoutPlansController(
    IWorkoutPlanService workoutPlanService,
    IMemberAccessGuard memberAccessGuard) : ControllerBase
{
    /// <summary>
    /// Bóc tách bản nháp giáo án từ tệp .docx/.pdf (tối đa 10 MB, 10 lượt/ngày/PT, timeout 20 giây).
    /// Kết quả chỉ là bản nháp để PT rà soát trước khi lưu chính thức.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("workout-plans/extract")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 11 * 1024 * 1024)]
    public async Task<ActionResult<AiExtractResponseDto>> ExtractDraft(
        IFormFile? file,
        CancellationToken ct = default)
    {
        if (file is null)
        {
            throw new DomainException(
                "INVALID_EXTRACT_FILE",
                "Vui lòng chọn tệp giáo án (.docx hoặc .pdf) để bóc tách.",
                400);
        }

        var actorId = GetCurrentActorId();
        await using var stream = file.OpenReadStream();
        var result = await workoutPlanService.ExtractDraftFromFileAsync(
            actorId,
            file.FileName,
            file.Length,
            stream,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Xem hạn mức bóc tách AI còn lại trong ngày (múi giờ Việt Nam).
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpGet("workout-plans/extract/quota")]
    public async Task<ActionResult<WorkoutQuotaDto>> GetExtractQuota(CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var quota = await workoutPlanService.GetTodayExtractQuotaAsync(actorId, ct);
        return Ok(quota);
    }

    /// <summary>
    /// Danh sách hội viên có thể gán giáo án (chỉ trả tên và cờ cảnh báo chấn thương, không lộ email/SĐT).
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpGet("workout-plans/members")]
    public async Task<ActionResult<IReadOnlyList<WorkoutMemberOptionDto>>> ListAvailableMembers(
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var isAdmin = User.IsInRole(nameof(UserRole.Admin));
        var items = await workoutPlanService.ListAvailableMembersAsync(actorId, isAdmin, ct);
        return Ok(items);
    }

    /// <summary>
    /// Danh sách giáo án: PT chỉ xem giáo án mình soạn, Admin xem tất cả.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpGet("workout-plans")]
    public async Task<ActionResult<IReadOnlyList<WorkoutPlanDto>>> ListPlans(
        [FromQuery] Guid? memberId,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var isAdmin = User.IsInRole(nameof(UserRole.Admin));
        var items = await workoutPlanService.ListPlansAsync(actorId, isAdmin, memberId, ct);
        return Ok(items);
    }

    /// <summary>
    /// Xem chi tiết một giáo án (Hội viên sở hữu chỉ xem bản đã xuất bản, PT sở hữu hoặc Admin).
    /// </summary>
    [RequireActiveMembership]
    [HttpGet("workout-plans/{id:guid}")]
    public async Task<ActionResult<WorkoutPlanDto>> GetPlanById(Guid id, CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var actorRole = ResolveActorRole();
        var plan = await workoutPlanService.GetPlanByIdAsync(actorId, actorRole, id, ct);
        return Ok(plan);
    }

    /// <summary>
    /// Tạo giáo án mới (bản nháp hoặc xuất bản ngay). Nguồn PtAiExtract bắt buộc ReviewedByPt=true khi xuất bản.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("workout-plans")]
    public async Task<ActionResult<WorkoutPlanDto>> CreatePlan(
        [FromBody] CreateWorkoutPlanRequest request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var isAdmin = User.IsInRole(nameof(UserRole.Admin));
        if (!isAdmin)
        {
            await memberAccessGuard.EnsurePtCanAccessMemberAsync(actorId, request.MemberId, ct);
        }

        var created = await workoutPlanService.CreatePlanAsync(
            actorId,
            isAdmin,
            request,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Cập nhật tiêu đề, mô tả và danh sách bài tập của giáo án.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPut("workout-plans/{id:guid}")]
    public async Task<ActionResult<WorkoutPlanDto>> UpdatePlan(
        Guid id,
        [FromBody] UpdateWorkoutPlanRequest request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var isAdmin = User.IsInRole(nameof(UserRole.Admin));
        var updated = await workoutPlanService.UpdatePlanAsync(
            actorId,
            isAdmin,
            id,
            request,
            GetIpAddress(),
            ct);
        return Ok(updated);
    }

    /// <summary>
    /// Xuất bản giáo án làm lộ trình mặc định chính của hội viên (BR-05).
    /// Nguồn PtAiExtract bắt buộc ReviewedByPt=true.
    /// </summary>
    [Authorize(Policy = "PtOrAdmin")]
    [HttpPost("workout-plans/{id:guid}/publish")]
    public async Task<ActionResult<WorkoutPlanDto>> PublishPlan(
        Guid id,
        [FromBody] PublishWorkoutPlanRequest? request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var isAdmin = User.IsInRole(nameof(UserRole.Admin));
        var published = await workoutPlanService.PublishPlanAsync(
            actorId,
            isAdmin,
            id,
            request?.ReviewedByPt ?? false,
            GetIpAddress(),
            ct);
        return Ok(published);
    }

    /// <summary>
    /// Hội viên xem giáo án PT mặc định chính đang áp dụng (BR-05) kèm cờ cảnh báo chấn thương (BR-25).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpGet("member/workout-plans")]
    public async Task<ActionResult<MemberActiveWorkoutPlanResponse>> GetMemberActivePlan(
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var result = await workoutPlanService.GetMemberActivePlanAsync(memberId, ct);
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

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Equipment;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class ExercisesController(IExerciseLibraryService exerciseLibraryService) : ControllerBase
{
    /// <summary>
    /// Danh sách bài tập, hỗ trợ lọc theo nhóm cơ chính, thiết bị liên kết và từ khóa.
    /// </summary>
    [HttpGet("exercises")]
    public async Task<ActionResult<IReadOnlyList<ExerciseDto>>> ListExercises(
        [FromQuery] string? muscleGroup,
        [FromQuery] Guid? equipmentId,
        [FromQuery] string? search,
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        MuscleGroup? parsedMuscle = null;
        if (!string.IsNullOrWhiteSpace(muscleGroup))
        {
            if (!ExerciseLabels.TryParseMuscleGroup(muscleGroup, out var validMuscle))
            {
                throw new DomainException(
                    "INVALID_MUSCLE_GROUP",
                    "Nhóm cơ không hợp lệ.",
                    400);
            }

            parsedMuscle = validMuscle;
        }

        var canSeeInactive = includeInactive && User.IsInRole(nameof(UserRole.Admin));
        var items = await exerciseLibraryService.ListExercisesAsync(
            parsedMuscle,
            equipmentId,
            search,
            canSeeInactive,
            ct);
        return Ok(items);
    }

    /// <summary>
    /// Tra cứu danh sách bài tập theo mã QR tĩnh thiết bị.
    /// Nếu người gọi là Hội viên, tự động đối chiếu chấn thương đang hoạt động để gắn cảnh báo đỏ.
    /// </summary>
    [HttpGet("equipment/by-code/{code}/exercises")]
    public async Task<ActionResult<EquipmentExercisesResponseDto>> GetExercisesByEquipmentCode(
        string code,
        CancellationToken ct = default)
    {
        Guid? memberId = null;
        if (User.IsInRole(nameof(UserRole.Member)))
        {
            memberId = TryGetCurrentUserId();
        }

        var result = await exerciseLibraryService.GetExercisesByEquipmentCodeAsync(code, memberId, ct);
        return Ok(result);
    }

    /// <summary>
    /// Danh mục thực phẩm Việt Nam phục vụ module dinh dưỡng M7.
    /// </summary>
    [HttpGet("foods")]
    public async Task<ActionResult<IReadOnlyList<FoodItemDto>>> ListFoods(
        [FromQuery] bool? snackOnly,
        [FromQuery] string? search,
        CancellationToken ct = default)
    {
        var items = await exerciseLibraryService.ListFoodItemsAsync(snackOnly, search, ct);
        return Ok(items);
    }

    /// <summary>
    /// Quản trị viên tạo bài tập mới kèm thiết bị và danh sách chấn thương chống chỉ định.
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/exercises")]
    public async Task<ActionResult<ExerciseDto>> CreateExercise(
        [FromBody] CreateExerciseRequest request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var created = await exerciseLibraryService.CreateExerciseAsync(
            actorId,
            request,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Quản trị viên cập nhật thông tin bài tập, thiết bị và chấn thương chống chỉ định.
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPatch("admin/exercises/{id:guid}")]
    public async Task<ActionResult<ExerciseDto>> UpdateExercise(
        Guid id,
        [FromBody] UpdateExerciseRequest request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var updated = await exerciseLibraryService.UpdateExerciseAsync(
            actorId,
            id,
            request,
            GetIpAddress(),
            ct);
        return Ok(updated);
    }

    /// <summary>
    /// Quản trị viên tải video hướng dẫn bài tập (.mp4/.webm, tối đa 15 MB, kiểm tra magic bytes phía máy chủ).
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/exercises/{id:guid}/video")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 16 * 1024 * 1024)]
    public async Task<ActionResult<ExerciseDto>> UploadVideo(
        Guid id,
        IFormFile? file,
        CancellationToken ct = default)
    {
        if (file is null)
        {
            throw new DomainException(
                "INVALID_VIDEO_FILE",
                "Vui lòng chọn tệp video (.mp4 hoặc .webm) để tải lên.",
                400);
        }

        var actorId = GetCurrentActorId();
        await using var stream = file.OpenReadStream();
        var updated = await exerciseLibraryService.UploadExerciseVideoAsync(
            actorId,
            id,
            file.FileName,
            file.Length,
            stream,
            GetIpAddress(),
            ct);
        return Ok(updated);
    }

    private Guid? TryGetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var userId) ? userId : null;
    }

    private Guid GetCurrentActorId() =>
        TryGetCurrentUserId()
        ?? throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

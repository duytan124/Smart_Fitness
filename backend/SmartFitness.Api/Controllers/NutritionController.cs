using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Nutrition;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class NutritionController(INutritionService nutritionService) : ControllerBase
{
    /// <summary>
    /// Lấy (hoặc khởi tạo bản chụp bất biến theo BR-23) mục tiêu dinh dưỡng hằng ngày của hội viên.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpGet("nutrition/targets")]
    public async Task<ActionResult<DailyNutritionTargetDto>> GetDailyTarget(
        [FromQuery] DateOnly? date,
        [FromQuery] bool? isTrainingDay = null,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var targetDate = date ?? VietnamTime.Today;
        var result = await nutritionService.GetOrCreateDailyTargetAsync(
            memberId,
            targetDate,
            isTrainingDay,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Chuyển đổi Ngày tập / Ngày nghỉ cho DUY NHẤT ngày hôm nay (giờ Việt Nam Asia/Ho_Chi_Minh).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPatch("nutrition/targets/today/day-type")]
    public async Task<ActionResult<DailyNutritionTargetDto>> UpdateTodayDayType(
        [FromBody] UpdateDayTypeRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var result = await nutritionService.UpdateTodayDayTypeAsync(
            memberId,
            request,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Ghi nhận món ăn trong ngày (macro tính hoàn toàn phía máy chủ; bữa phụ kiểm soát theo BR-23).
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPost("nutrition/intake")]
    public async Task<ActionResult<DailyIntakeLogDto>> LogIntake(
        [FromBody] LogIntakeRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var created = await nutritionService.LogIntakeAsync(
            memberId,
            request,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Cập nhật món ăn hoặc khẩu phần của một bản ghi bữa ăn thuộc sở hữu của chính hội viên.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpPatch("nutrition/intake/{id:guid}")]
    public async Task<ActionResult<DailyIntakeLogDto>> UpdateIntake(
        Guid id,
        [FromBody] UpdateIntakeRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var updated = await nutritionService.UpdateIntakeAsync(
            memberId,
            id,
            request,
            GetIpAddress(),
            ct);
        return Ok(updated);
    }

    /// <summary>
    /// Xóa một bản ghi bữa ăn thuộc sở hữu của chính hội viên.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpDelete("nutrition/intake/{id:guid}")]
    public async Task<IActionResult> DeleteIntake(
        Guid id,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        await nutritionService.DeleteIntakeAsync(memberId, id, GetIpAddress(), ct);
        return NoContent();
    }

    /// <summary>
    /// Tổng hợp mục tiêu, nhật ký bữa ăn, tổng lượng và tỷ lệ hoàn thành trong ngày của hội viên hiện tại.
    /// </summary>
    [Authorize(Policy = "MemberOnly")]
    [RequireActiveMembership]
    [HttpGet("nutrition/summary")]
    public async Task<ActionResult<DailyNutritionSummaryDto>> GetDailySummary(
        [FromQuery] DateOnly? date,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentActorId();
        var targetDate = date ?? VietnamTime.Today;
        var result = await nutritionService.GetDailySummaryAsync(memberId, targetDate, ct);
        return Ok(result);
    }

    /// <summary>
    /// Xem tổng hợp dinh dưỡng theo ngày của một hội viên (chỉ cho phép chính hội viên, PT hoặc Admin).
    /// </summary>
    [RequireActiveMembership]
    [HttpGet("members/{memberId:guid}/nutrition/summary")]
    public async Task<ActionResult<DailyNutritionSummaryDto>> GetMemberDailySummary(
        Guid memberId,
        [FromQuery] DateOnly? date,
        CancellationToken ct = default)
    {
        var requesterId = GetCurrentActorId();
        var role = ResolveActorRole();
        var targetDate = date ?? VietnamTime.Today;
        var result = await nutritionService.GetMemberDailySummaryAsync(
            memberId,
            targetDate,
            requesterId,
            role,
            ct);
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

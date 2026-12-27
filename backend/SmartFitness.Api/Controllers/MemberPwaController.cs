using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Notifications;
using SmartFitness.Core.DTOs.Pwa;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

/// <summary>
/// API phục vụ các tiện ích PWA Hội viên: Theo dõi nước uống, Nhắc uống Web Push từ máy chủ,
/// Chụp & tải lên ảnh bữa ăn (đã nén), và kết nối Strava qua Web OAuth.
/// </summary>
[ApiController]
[Route("api/v1")]
[Authorize(Policy = "MemberOnly")]
public sealed class MemberPwaController(IMemberPwaService memberPwaService) : ControllerBase
{
    [HttpGet("member/pwa/water")]
    public async Task<ActionResult<DailyWaterSummaryDto>> GetWaterSummary(
        [FromQuery] DateOnly? date = null,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.GetWaterSummaryAsync(memberId, date, ct);
        return Ok(result);
    }

    [RequireActiveMembership]
    [HttpPost("member/pwa/water/add")]
    public async Task<ActionResult<DailyWaterSummaryDto>> AddWater(
        [FromBody] AddWaterIntakeRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.AddWaterAsync(memberId, request, GetIpAddress(), ct);
        return Ok(result);
    }

    [RequireActiveMembership]
    [HttpPost("member/pwa/water/undo")]
    public async Task<ActionResult<DailyWaterSummaryDto>> UndoWater(
        [FromBody] UndoWaterIntakeRequest? request = null,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.UndoLastWaterAsync(memberId, request?.Date, GetIpAddress(), ct);
        return Ok(result);
    }

    [HttpGet("member/pwa/water-reminder")]
    public async Task<ActionResult<WaterReminderSettingsDto>> GetWaterReminder(
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.GetWaterReminderAsync(memberId, ct);
        return Ok(result);
    }

    [HttpPut("member/pwa/water-reminder")]
    public async Task<ActionResult<WaterReminderSettingsDto>> UpdateWaterReminder(
        [FromBody] UpdateWaterReminderRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.UpdateWaterReminderAsync(memberId, request, GetIpAddress(), ct);
        return Ok(result);
    }

    [RequireActiveMembership]
    [HttpPost("member/pwa/water-reminder/test")]
    public async Task<ActionResult<NotificationDto>> DispatchWaterReminderNow(
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.DispatchWaterReminderNowAsync(memberId, ct);
        return Ok(result);
    }

    [RequireActiveMembership]
    [HttpPost("member/pwa/meal-photo")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<MealPhotoUploadResultDto>> UploadMealPhoto(
        [FromForm] IFormFile? file,
        [FromForm] string? mealType = null,
        [FromForm] DateOnly? logDate = null,
        CancellationToken ct = default)
    {
        if (file is null || file.Length <= 0)
        {
            throw new DomainException(
                "INVALID_IMAGE_FILE",
                "Vui lòng chọn hoặc chụp ảnh bữa ăn hợp lệ.",
                400);
        }

        var memberId = GetCurrentMemberId();
        await using var stream = file.OpenReadStream();
        var result = await memberPwaService.UploadMealPhotoAsync(
            memberId,
            file.FileName,
            file.Length,
            stream,
            mealType,
            logDate,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("integrations/strava/status")]
    public async Task<ActionResult<StravaStatusDto>> GetStravaStatus(
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.GetStravaStatusAsync(memberId, ct);
        return Ok(result);
    }

    [RequireActiveMembership]
    [HttpGet("integrations/strava/authorize-url")]
    public ActionResult<StravaAuthorizeUrlDto> GetStravaAuthorizeUrl(
        [FromQuery] string redirectUri)
    {
        var memberId = GetCurrentMemberId();
        var result = memberPwaService.BuildStravaAuthorizeUrl(memberId, redirectUri);
        return Ok(result);
    }

    [RequireActiveMembership]
    [HttpPost("integrations/strava/exchange")]
    public async Task<ActionResult<StravaStatusDto>> ExchangeStravaCode(
        [FromBody] StravaExchangeRequest request,
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.ExchangeStravaCodeAsync(memberId, request, GetIpAddress(), ct);
        return Ok(result);
    }

    [HttpDelete("integrations/strava")]
    public async Task<ActionResult<StravaStatusDto>> DisconnectStrava(
        CancellationToken ct = default)
    {
        var memberId = GetCurrentMemberId();
        var result = await memberPwaService.DisconnectStravaAsync(memberId, GetIpAddress(), ct);
        return Ok(result);
    }

    private Guid GetCurrentMemberId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var userId)
            ? userId
            : throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
    }

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

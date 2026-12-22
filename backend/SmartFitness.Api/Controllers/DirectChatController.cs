using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Chat;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

/// <summary>
/// Chat trực tiếp thời gian thực giữa Hội viên và Huấn luyện viên (REQ-35, BR-30, BR-36).
/// KHÔNG gắn [RequireActiveMembership] để hội viên hết hạn/bảo lưu/đổi PT vẫn đọc được toàn bộ lịch sử cũ.
/// </summary>
[ApiController]
[Route("api/v1/chat")]
[Authorize]
public sealed class DirectChatController(IDirectChatService directChatService) : ControllerBase
{
    [HttpGet("threads")]
    public async Task<ActionResult<IReadOnlyList<DirectChatThreadDto>>> ListThreads(
        CancellationToken ct = default)
    {
        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        var threads = await directChatService.ListThreadsAsync(userId, role, ct);
        return Ok(threads);
    }

    [HttpPost("threads/ensure")]
    public async Task<ActionResult<DirectChatThreadDto>> EnsureThread(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EnsureDirectChatThreadRequest? request = null,
        CancellationToken ct = default)
    {
        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        var thread = await directChatService.EnsureThreadForSubscriptionAsync(
            userId,
            role,
            request?.SubscriptionId,
            ct);
        return Ok(thread);
    }

    [HttpGet("threads/{id:guid}/messages")]
    public async Task<ActionResult<DirectChatHistoryDto>> GetMessages(
        Guid id,
        [FromQuery] long? beforeId = null,
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        var history = await directChatService.GetMessagesAsync(userId, role, id, beforeId, limit, ct);
        return Ok(history);
    }

    [HttpPost("threads/{id:guid}/messages")]
    public async Task<ActionResult<DirectChatMessageDto>> SendMessage(
        Guid id,
        [FromBody] SendDirectChatMessageRequest request,
        CancellationToken ct = default)
    {
        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        var message = await directChatService.SendMessageAsync(
            userId,
            role,
            id,
            request.Text,
            request.ImageUrl,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, message);
    }

    [HttpPost("threads/{id:guid}/image")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<ActionResult<DirectChatMessageDto>> UploadImageMessage(
        Guid id,
        IFormFile? file,
        [FromForm] string? caption = null,
        CancellationToken ct = default)
    {
        if (file is null)
        {
            throw new DomainException(
                "INVALID_IMAGE_FILE",
                "Vui lòng chọn tệp hình ảnh (.jpg, .jpeg, .png hoặc .webp) để gửi.",
                400);
        }

        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        await using var stream = file.OpenReadStream();
        var message = await directChatService.UploadImageMessageAsync(
            userId,
            role,
            id,
            file.FileName,
            file.Length,
            stream,
            caption,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, message);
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

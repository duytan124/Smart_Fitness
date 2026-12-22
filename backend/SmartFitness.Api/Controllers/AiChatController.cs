using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public sealed class AiChatController(IAiChatbotService chatbotService) : ControllerBase
{
    /// <summary>
    /// Lấy lịch sử hội thoại trợ lý AI theo cursor pagination (beforeId, limit tối đa 50).
    /// KHÔNG gắn [RequireActiveMembership] theo BR-36/BR-38.
    /// </summary>
    [HttpGet("ai/chat/messages")]
    public async Task<ActionResult<AiChatHistoryDto>> GetMessages(
        [FromQuery] long? beforeId = null,
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        var result = await chatbotService.GetMessagesAsync(userId, role, beforeId, limit, ct);
        return Ok(result);
    }

    /// <summary>
    /// Gửi câu hỏi tới trợ lý AI RAG phân tầng theo trạng thái gói hội viên (BR-36, BR-37, BR-38).
    /// KHÔNG gắn [RequireActiveMembership].
    /// </summary>
    [HttpPost("ai/chat")]
    public async Task<ActionResult<AiChatReplyDto>> SendMessage(
        [FromBody] SendAiChatRequest request,
        CancellationToken ct = default)
    {
        var userId = GetCurrentActorId();
        var role = ResolveActorRole();
        var result = await chatbotService.SendMessageAsync(
            userId,
            role,
            request.Question,
            GetIpAddress(),
            ct);
        return Ok(result);
    }

    /// <summary>
    /// Danh sách toàn bộ tài liệu tri thức RAG (Public &amp; Internal) dành cho Quản trị viên.
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpGet("admin/knowledge-docs")]
    public async Task<ActionResult<IReadOnlyList<KnowledgeDocDto>>> ListDocs(CancellationToken ct = default)
    {
        var items = await chatbotService.ListDocsAsync(ct);
        return Ok(items);
    }

    /// <summary>
    /// Tạo mới tài liệu tri thức RAG cho trợ lý AI (chỉ Admin).
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/knowledge-docs")]
    public async Task<ActionResult<KnowledgeDocDto>> CreateDoc(
        [FromBody] CreateKnowledgeDocRequest request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var created = await chatbotService.CreateDocAsync(request, actorId, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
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

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/admin/ai-keys")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminAiKeysController(IAiKeyPoolService aiKeyPoolService) : ControllerBase
{
    /// <summary>
    /// Danh sách khóa API AI trong Pool (chỉ hiển thị gợi ý 4 ký tự cuối, tuyệt đối không trả ciphertext hoặc khóa gốc).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AiApiKeyDto>>> ListKeys(CancellationToken ct = default)
    {
        var items = await aiKeyPoolService.ListKeysAsync(ct);
        return Ok(items);
    }

    /// <summary>
    /// Thêm khóa API mới vào Pool (mã hóa AES-256-GCM khi lưu trữ).
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<AiApiKeyDto>> AddKey(
        [FromBody] AddAiApiKeyRequest request,
        CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        var created = await aiKeyPoolService.AddKeyAsync(
            request.Provider,
            request.Label,
            request.ApiKey,
            actorId,
            GetIpAddress(),
            ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Xóa một khóa API khỏi Pool.
    /// </summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteKey(Guid id, CancellationToken ct = default)
    {
        var actorId = GetCurrentActorId();
        await aiKeyPoolService.DeleteKeyAsync(id, actorId, GetIpAddress(), ct);
        return NoContent();
    }

    private Guid GetCurrentActorId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Guid.TryParse(raw, out var actorId)
            ? actorId
            : throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
    }

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

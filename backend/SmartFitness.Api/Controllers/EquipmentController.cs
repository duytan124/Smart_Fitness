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
public sealed class EquipmentController(IEquipmentService equipmentService) : ControllerBase
{
    /// <summary>
    /// Danh sách thiết bị phòng tập, hỗ trợ lọc theo trạng thái (4 trạng thái BR-02), khu vực và từ khóa.
    /// </summary>
    [HttpGet("equipment")]
    public async Task<ActionResult<IReadOnlyList<EquipmentDto>>> List(
        [FromQuery] string? status,
        [FromQuery] string? zone,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        GymEquipmentStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EquipmentLabels.TryParseStatus(status, out var validStatus))
            {
                throw new DomainException(
                    "INVALID_EQUIPMENT_STATUS",
                    "Trạng thái thiết bị không hợp lệ. Chỉ chấp nhận: Sẵn sàng (Available), Đang bảo trì (Maintenance), Hỏng (Broken), Ngừng sử dụng (Decommissioned).",
                    400);
            }

            parsedStatus = validStatus;
        }

        var items = await equipmentService.ListAsync(parsedStatus, zone, search, ct);
        return Ok(items);
    }

    /// <summary>
    /// Tra cứu thiết bị bằng mã QR tĩnh (chỉ chứa mã thiết bị, không chứa PII theo BR-04).
    /// </summary>
    [HttpGet("equipment/by-code/{code}")]
    public async Task<ActionResult<EquipmentLookupDto>> LookupByCode(
        string code,
        CancellationToken ct)
    {
        var item = await equipmentService.LookupByCodeAsync(code, ct);
        return Ok(item);
    }

    /// <summary>
    /// Quản trị viên thêm thiết bị mới (mã thiết bị chuẩn hóa in hoa và duy nhất).
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/equipment")]
    public async Task<ActionResult<EquipmentDto>> Create(
        [FromBody] CreateEquipmentRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var created = await equipmentService.CreateAsync(actorId, request, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Quản trị viên cập nhật thông tin thiết bị (nếu đổi trạng thái bắt buộc kèm ghi chú bảo trì).
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPatch("admin/equipment/{id:guid}")]
    public async Task<ActionResult<EquipmentDto>> Update(
        Guid id,
        [FromBody] UpdateEquipmentRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var updated = await equipmentService.UpdateAsync(actorId, id, request, GetIpAddress(), ct);
        return Ok(updated);
    }

    /// <summary>
    /// Quản trị viên ghi nhận bảo trì và chuyển trạng thái thiết bị.
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpPost("admin/equipment/{id:guid}/maintenance")]
    public async Task<ActionResult<EquipmentMaintenanceLogDto>> RecordMaintenance(
        Guid id,
        [FromBody] RecordMaintenanceRequest request,
        CancellationToken ct)
    {
        var actorId = GetCurrentActorId();
        var log = await equipmentService.RecordMaintenanceAsync(actorId, id, request, GetIpAddress(), ct);
        return StatusCode(StatusCodes.Status201Created, log);
    }

    /// <summary>
    /// Quản trị viên xem toàn bộ lịch sử bảo trì thiết bị (giữ nguyên cả khi đã ngừng sử dụng).
    /// </summary>
    [Authorize(Policy = "AdminOnly")]
    [HttpGet("admin/equipment/{id:guid}/maintenance")]
    public async Task<ActionResult<IReadOnlyList<EquipmentMaintenanceLogDto>>> ListMaintenanceLogs(
        Guid id,
        CancellationToken ct)
    {
        var logs = await equipmentService.ListMaintenanceLogsAsync(id, ct);
        return Ok(logs);
    }

    private Guid GetCurrentActorId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!Guid.TryParse(raw, out var actorId))
        {
            throw new DomainException("UNAUTHORIZED", "Vui lòng đăng nhập để tiếp tục.", 401);
        }

        return actorId;
    }

    private string? GetIpAddress() =>
        HttpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString();
}

namespace SmartFitness.Core.Enums;

/// <summary>
/// Trạng thái thiết bị phòng tập theo BR-02: chỉ gồm đúng 4 trạng thái cố định,
/// không có trạng thái "bận" và không hỗ trợ đặt chỗ thiết bị.
/// </summary>
public enum GymEquipmentStatus
{
    Available,
    Maintenance,
    Broken,
    Decommissioned
}

public static class EquipmentLabels
{
    public static string ToVietnameseLabel(this GymEquipmentStatus status) => status switch
    {
        GymEquipmentStatus.Available => "Sẵn sàng",
        GymEquipmentStatus.Maintenance => "Đang bảo trì",
        GymEquipmentStatus.Broken => "Hỏng",
        GymEquipmentStatus.Decommissioned => "Ngừng sử dụng",
        _ => status.ToString()
    };

    public static bool TryParseStatus(string? raw, out GymEquipmentStatus status)
    {
        status = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out status)
            && Enum.IsDefined(status);
    }
}

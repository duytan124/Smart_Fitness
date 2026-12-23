namespace SmartFitness.Core.Enums;

public enum NotificationType
{
    PtReminder,
    SubscriptionExpiring,
    Retention,
    BookingUpdate,
    WaterReminder,
    System
}

public static class NotificationTypeLabels
{
    public static readonly IReadOnlyDictionary<NotificationType, string> Vietnamese =
        new Dictionary<NotificationType, string>
        {
            [NotificationType.PtReminder] = "Nhắc lịch tập PT",
            [NotificationType.SubscriptionExpiring] = "Gói tập sắp hết hạn",
            [NotificationType.Retention] = "Chăm sóc hội viên",
            [NotificationType.BookingUpdate] = "Cập nhật lịch hẹn",
            [NotificationType.WaterReminder] = "Nhắc uống nước",
            [NotificationType.System] = "Hệ thống"
        };

    public static string ToVietnameseLabel(this NotificationType type) =>
        Vietnamese.TryGetValue(type, out var label) ? label : type.ToString();
}

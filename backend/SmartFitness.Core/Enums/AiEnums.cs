namespace SmartFitness.Core.Enums;

public enum AiKeyStatus
{
    Active,
    CoolingDown,
    Disabled
}

public enum AiRoadmapSource
{
    Gemini,
    TemplateFallback
}

public static class AiLabels
{
    public static string ToVietnameseLabel(this AiKeyStatus status) => status switch
    {
        AiKeyStatus.Active => "Đang hoạt động",
        AiKeyStatus.CoolingDown => "Tạm nghỉ (Cooldown)",
        AiKeyStatus.Disabled => "Đã vô hiệu hóa",
        _ => status.ToString()
    };

    public static string ToVietnameseLabel(this AiRoadmapSource source, bool isUnder18 = false) => source switch
    {
        AiRoadmapSource.Gemini => "Gemini AI",
        AiRoadmapSource.TemplateFallback => isUnder18
            ? "Lộ trình mẫu an toàn (<18 tuổi)"
            : "Lộ trình mẫu theo TDEE",
        _ => source.ToString()
    };
}

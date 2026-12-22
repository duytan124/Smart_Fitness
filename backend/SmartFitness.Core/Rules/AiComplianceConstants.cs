namespace SmartFitness.Core.Rules;

/// <summary>
/// Các thông điệp tuân thủ bắt buộc theo BR-37 và hằng số giới hạn theo TBD-04.
/// </summary>
public static class AiComplianceConstants
{
    public const string MedicalDisclaimerVi =
        "Nội dung chỉ mang tính tham khảo hỗ trợ tập luyện và dinh dưỡng, không thay thế chẩn đoán hay tư vấn y khoa chuyên nghiệp.";

    public const string AiDisclosureVi =
        "Nội dung này được tạo tự động bởi hệ thống AI (Smart Fitness).";

    public const string EscalationHintVi =
        "Nếu bạn có bệnh lý nền, đau cấp tính hoặc cần giáo án cá nhân hóa sâu hơn, hãy trao đổi trực tiếp với Huấn luyện viên (PT) hoặc quầy Lễ tân.";

    public const int DailyRoadmapLimit = 3;
    public const int MaxAiAttempts = 2; // 1 lần đầu + 1 lần thử lại chuyển khóa (failover)
    public const int DefaultCooldownSeconds = 60;
    public const int DefaultRoadmapTimeoutSeconds = 20;
    public const int DefaultChatTimeoutSeconds = 20;
    public const int ChatBurstRateLimitMaxMessages = 15;
    public const int ChatBurstRateLimitWindowSeconds = 60;
    public const int ChatFaqCacheTtlMinutes = 10;
    public const int ChatMaxQuestionLength = 1000;
    public const int ChatDefaultPageSize = 20;
    public const int ChatMaxPageSize = 50;
    public const string ChatTierPublic = "Public";
    public const string ChatTierFull = "Full";
    public const string DefaultGeminiProvider = "gemini";
    public const string DefaultGeminiModel = "gemini-2.5-flash";
}

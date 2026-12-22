namespace SmartFitness.Core.Rules;

public sealed record InjuryCatalogItem(string Code, string LabelVi, string DescriptionVi);

/// <summary>
/// Danh mục chấn thương và bệnh lý nền chuẩn hóa dùng chung giữa M1, M5, M6 và M7.
/// </summary>
public static class InjuryCatalog
{
    public const string KneeInjury = "KNEE_INJURY";
    public const string LowerBack = "LOWER_BACK";
    public const string ShoulderImpingement = "SHOULDER_IMPINGEMENT";
    public const string WristStrain = "WRIST_STRAIN";
    public const string AnkleSprain = "ANKLE_SPRAIN";
    public const string NeckCervical = "NECK_CERVICAL";
    public const string ElbowTendonitis = "ELBOW_TENDONITIS";
    public const string HipPain = "HIP_PAIN";
    public const string HeartHypertension = "HEART_HYPERTENSION";

    public static IReadOnlyList<InjuryCatalogItem> All { get; } =
    [
        new(
            KneeInjury,
            "Chấn thương đầu gối",
            "Đau khớp gối, tổn thương dây chằng/sụn chêm; cần hạn chế Squat sâu, nhảy cao hoặc tải nặng lên gối."),
        new(
            LowerBack,
            "Đau / thoát vị vùng thắt lưng",
            "Đau lưng dưới, phồng hoặc thoát vị đĩa đệm; cần tránh uốn gập lưng có tải và động tác Deadlift nặng."),
        new(
            ShoulderImpingement,
            "Hội chứng chèn ép khớp vai",
            "Viêm gân chóp xoay hoặc chèn ép khớp vai; cần hạn chế đẩy qua đầu và động tác mở vai góc rộng."),
        new(
            WristStrain,
            "Căng / chấn thương cổ tay",
            "Đau hoặc viêm bao gân cổ tay; cần giảm góc duỗi cổ tay khi chống đẩy, đẩy ngực hoặc giữ tạ nặng."),
        new(
            AnkleSprain,
            "Bong gân / chấn thương cổ chân",
            "Mất vững hoặc đau cổ chân; cần hạn chế chạy tốc độ cao, nhảy bục và bài tập đơn chân thiếu điểm tựa."),
        new(
            NeckCervical,
            "Đau / thoái hóa đốt sống cổ",
            "Căng cơ cổ gáy hoặc thoái hóa đốt sống cổ; cần tránh đặt tạ trực tiếp lên vai cổ và gập cổ đột ngột."),
        new(
            ElbowTendonitis,
            "Viêm gân khuỷu tay",
            "Đau mặt trong hoặc ngoài khuỷu tay (Tennis/Golfer elbow); cần điều chỉnh biên độ và giảm tải tay trước/sau."),
        new(
            HipPain,
            "Đau / hạn chế khớp háng",
            "Đau hoặc cứng khớp háng; cần điều chỉnh biên độ dạng hông, Squat và các bài đá chân biên độ lớn."),
        new(
            HeartHypertension,
            "Tim mạch / tăng huyết áp",
            "Tiền sử bệnh tim mạch hoặc huyết áp cao; cần kiểm soát cường độ nhịp tim, tránh nín thở Valsalva và theo dõi y tế.")
    ];

    private static readonly Dictionary<string, InjuryCatalogItem> ItemsByCode =
        All.ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);

    public static bool IsValid(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        return ItemsByCode.ContainsKey(code.Trim());
    }

    public static bool TryGet(string? code, out InjuryCatalogItem? item)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            item = null;
            return false;
        }

        return ItemsByCode.TryGetValue(code.Trim(), out item);
    }

    public static string GetLabelVi(string code)
    {
        return TryGet(code, out var item) && item is not null
            ? item.LabelVi
            : code;
    }
}

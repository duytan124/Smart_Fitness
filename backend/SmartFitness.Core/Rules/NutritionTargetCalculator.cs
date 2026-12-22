using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

public sealed record NutritionSourceRef(
    int Order,
    string Code,
    string Title,
    string Reference);

public sealed record NutritionTargetResult(
    decimal Bmi,
    decimal? ReeKcal,
    decimal? TdeeKcal,
    decimal Pal,
    bool IsTrainingDay,
    bool IsUnder18,
    FitnessGoal Goal,
    decimal? TargetKcal,
    decimal? ProteinG,
    decimal? CarbG,
    decimal? FatG,
    int BaseWaterMl,
    int WaterMl,
    bool BmiAdjustedClampApplied,
    decimal? AdjustedMacroWeightKg,
    bool CalorieFloorApplied,
    bool CarbFloorApplied,
    string WeeklyActivityNoteVi,
    string GuidanceVi,
    string FormulaVersion,
    IReadOnlyList<NutritionSourceRef> Sources);

/// <summary>
/// Tính toán định mức dinh dưỡng hằng ngày hoàn toàn tất định (KHÔNG gọi AI).
/// Tuân thủ TBD-06 (9 nguồn chuẩn khoa học), BR-06 (A &lt; 18 tắt tự động tính Calo/Macro)
/// và BR-23 (chuẩn hóa dữ liệu bất biến theo ngày).
/// </summary>
/// <remarks>
/// Lưu ý về sàn Carbohydrate: theo USDA DGA, mức tối thiểu là 100 g/ngày.
/// Khi sàn calo thấp kết hợp nhu cầu protein/chất béo cao, việc áp sàn 100 g carb
/// có thể khiến tổng năng lượng từ macro (<c>P×4 + C×4 + F×9</c>) nhỉnh hơn nhẹ so với <c>TargetKcal</c>.
/// Hệ thống giữ nguyên <c>TargetKcal</c> và thông báo rõ trong trường <c>GuidanceVi</c>.
/// </remarks>
public static class NutritionTargetCalculator
{
    public const string FormulaVersion = "tbd06-9sources-v1";
    public const int TrainingDayWaterBonusMl = 500;
    public const decimal MinCarbG = 100m;
    public const decimal BmiClampThreshold = 30m;

    public const string AdultWeeklyActivityNoteVi =
        "Theo WHO (2020), người trưởng thành nên thực hiện 150–300 phút vận động hiếu khí cường độ vừa (hoặc 75–150 phút cường độ mạnh) mỗi tuần, kèm bài tập kháng lực cho các nhóm cơ chính ít nhất 2 ngày/tuần.";

    public const string YouthWeeklyActivityNoteVi =
        "Theo WHO (2020), người dưới 18 tuổi nên duy trì trung bình ít nhất 60 phút hoạt động thể chất cường độ vừa đến mạnh mỗi ngày, kết hợp bài tập tăng cường cơ và xương ít nhất 3 ngày/tuần.";

    public static IReadOnlyList<NutritionSourceRef> NineStandardSources { get; } =
    [
        new(
            1,
            "MIFFLIN_ST_JEOR_1990",
            "Mifflin-St Jeor (1990) — REE",
            "Mifflin MD et al. Am J Clin Nutr. 1990;51(2):241-247. Ước tính năng lượng nghỉ cơ bản (REE)."),
        new(
            2,
            "FAO_WHO_UNU_2004",
            "FAO/WHO/UNU (2004) — PAL",
            "Human Energy Requirements (2004). Hệ số mức độ hoạt động thể lực PAL: 1,55 / 1,80 / 2,10."),
        new(
            3,
            "HALL_2011",
            "Hall et al. (2011) — Điều chỉnh năng lượng mục tiêu",
            "Hall KD et al. Lancet. 2011;378(9793):826-837. Điều chỉnh năng lượng theo mục tiêu (-500 / 0 / +300 kcal)."),
        new(
            4,
            "NHLBI_1998",
            "NHLBI (1998) — Sàn calo an toàn",
            "Clinical Guidelines on the Identification, Evaluation, and Treatment of Overweight and Obesity (1998). Sàn tối thiểu: 1.200 kcal (Nữ) / 1.500 kcal (Nam) / 1.350 kcal (Khác)."),
        new(
            5,
            "ISSN_2017",
            "ISSN (2017) — Định mức Protein",
            "Jäger R et al. J Int Soc Sports Nutr. 2017;14:20. Định mức protein g/kg: Giảm mỡ 2,0 / Tăng cơ 1,8 / Duy trì 1,6 g/kg."),
        new(
            6,
            "USDA_DGA_2020_2025",
            "USDA DGA (2020–2025) — Cân bằng Macro & BMI ≥ 30",
            "Dietary Guidelines for Americans 2020–2025. Cân bằng tỷ lệ chất béo (25% kcal, sàn 0,6 g/kg), carb tối thiểu 100 g/ngày và hiệu chỉnh cân nặng tính macro khi BMI ≥ 30."),
        new(
            7,
            "EFSA_2010",
            "EFSA (2010) — Nước uống nền hằng ngày",
            "EFSA Panel on Dietetic Products, Nutrition and Allergies (2010). Lượng nước nền: 2.000 ml (Nữ) / 2.500 ml (Nam) / 2.250 ml (Khác)."),
        new(
            8,
            "ACSM_2007",
            "ACSM (2007) — Bù nước ngày tập",
            "Sawka MN et al. Med Sci Sports Exerc. 2007;39(2):377-390. Bổ sung +500 ml nước trong ngày có tập luyện."),
        new(
            9,
            "WHO_2020",
            "WHO (2020) — Khung vận động hằng tuần",
            "WHO Guidelines on Physical Activity and Sedentary Behaviour (2020). Khuyến nghị thời lượng vận động hiếu khí và kháng lực hằng tuần.")
    ];

    public static decimal GetPal(ActivityLevel activityLevel) => activityLevel switch
    {
        ActivityLevel.Sedentary => 1.55m,
        ActivityLevel.Moderate => 1.80m,
        ActivityLevel.Active => 2.10m,
        _ => 1.55m
    };

    public static int GetBaseWaterMl(Gender? gender) => gender switch
    {
        Gender.Female => 2000,
        Gender.Male => 2500,
        Gender.Other => 2250,
        _ => 2250
    };

    public static NutritionTargetResult Calculate(
        DateOnly? dob,
        Gender? gender,
        decimal heightCm,
        decimal weightKg,
        ActivityLevel activityLevel,
        FitnessGoal goal,
        bool isTrainingDay,
        DateOnly today)
    {
        var bodyMetrics = BodyMetricsCalculator.Calculate(
            dob,
            gender,
            heightCm,
            weightKg,
            activityLevel,
            today);

        var pal = GetPal(activityLevel);
        var baseWaterMl = GetBaseWaterMl(gender);
        var waterMl = baseWaterMl + (isTrainingDay ? TrainingDayWaterBonusMl : 0);

        if (bodyMetrics.IsUnder18)
        {
            return new NutritionTargetResult(
                Bmi: bodyMetrics.Bmi,
                ReeKcal: null,
                TdeeKcal: null,
                Pal: pal,
                IsTrainingDay: isTrainingDay,
                IsUnder18: true,
                Goal: goal,
                TargetKcal: null,
                ProteinG: null,
                CarbG: null,
                FatG: null,
                BaseWaterMl: baseWaterMl,
                WaterMl: waterMl,
                BmiAdjustedClampApplied: false,
                AdjustedMacroWeightKg: null,
                CalorieFloorApplied: false,
                CarbFloorApplied: false,
                WeeklyActivityNoteVi: YouthWeeklyActivityNoteVi,
                GuidanceVi: "Hội viên dưới 18 tuổi (BR-06): hệ thống tắt tự động tính mục tiêu Calo và Macro để bảo đảm an toàn tăng trưởng. Vui lòng tham khảo ý kiến phụ huynh, bác sĩ hoặc chuyên gia dinh dưỡng nhi khoa để xây dựng chế độ ăn phù hợp. Định mức nước khuyến nghị vẫn được hiển thị để hỗ trợ bù nước hằng ngày.",
                FormulaVersion: FormulaVersion,
                Sources: NineStandardSources);
        }

        if (!bodyMetrics.TdeeKcal.HasValue)
        {
            var missingMessage = (!dob.HasValue, !gender.HasValue) switch
            {
                (true, true) => "Vui lòng cập nhật ngày sinh và giới tính trong hồ sơ cá nhân để hệ thống xác minh độ tuổi (BR-06) và tính mục tiêu Calo/Macro hằng ngày.",
                (true, false) => "Vui lòng cập nhật ngày sinh trong hồ sơ cá nhân để xác minh độ tuổi (BR-06) và tính mục tiêu Calo/Macro hằng ngày.",
                _ => "Vui lòng cập nhật giới tính trong hồ sơ cá nhân để hệ thống tính chính xác mục tiêu Calo/Macro và lượng nước hằng ngày."
            };

            return new NutritionTargetResult(
                Bmi: bodyMetrics.Bmi,
                ReeKcal: null,
                TdeeKcal: null,
                Pal: pal,
                IsTrainingDay: isTrainingDay,
                IsUnder18: false,
                Goal: goal,
                TargetKcal: null,
                ProteinG: null,
                CarbG: null,
                FatG: null,
                BaseWaterMl: baseWaterMl,
                WaterMl: waterMl,
                BmiAdjustedClampApplied: false,
                AdjustedMacroWeightKg: null,
                CalorieFloorApplied: false,
                CarbFloorApplied: false,
                WeeklyActivityNoteVi: AdultWeeklyActivityNoteVi,
                GuidanceVi: missingMessage,
                FormulaVersion: FormulaVersion,
                Sources: NineStandardSources);
        }

        var goalDelta = goal switch
        {
            FitnessGoal.LoseFat => -500m,
            FitnessGoal.Maintain => 0m,
            FitnessGoal.GainMuscle => 300m,
            _ => 0m
        };

        var trainingBonus = isTrainingDay
            ? (goal == FitnessGoal.LoseFat ? 100m : 150m)
            : 0m;

        var floorKcal = gender switch
        {
            Gender.Female => 1200m,
            Gender.Male => 1500m,
            _ => 1350m
        };

        var rawTargetKcal = Math.Round(
            bodyMetrics.TdeeKcal.Value + goalDelta + trainingBonus,
            0,
            MidpointRounding.AwayFromZero);
        var calorieFloorApplied = rawTargetKcal < floorKcal;
        var targetKcal = Math.Max(floorKcal, rawTargetKcal);

        var heightM = heightCm / 100m;
        decimal macroWeight;
        bool bmiClampApplied;
        if (bodyMetrics.Bmi >= BmiClampThreshold)
        {
            var idealWeight = 25m * (heightM * heightM);
            macroWeight = idealWeight + (0.25m * (weightKg - idealWeight));
            bmiClampApplied = true;
        }
        else
        {
            macroWeight = weightKg;
            bmiClampApplied = false;
        }

        var proteinPerKg = goal switch
        {
            FitnessGoal.LoseFat => 2.0m,
            FitnessGoal.GainMuscle => 1.8m,
            FitnessGoal.Maintain => 1.6m,
            _ => 1.6m
        };

        var proteinG = Math.Round(macroWeight * proteinPerKg, 0, MidpointRounding.AwayFromZero);
        var fatFromShare = targetKcal * 0.25m / 9m;
        var fatFloor = macroWeight * 0.6m;
        var fatG = Math.Round(Math.Max(fatFromShare, fatFloor), 0, MidpointRounding.AwayFromZero);

        var carbKcal = targetKcal - (proteinG * 4m) - (fatG * 9m);
        var rawCarbG = Math.Round(carbKcal / 4m, 0, MidpointRounding.AwayFromZero);
        var carbFloorApplied = rawCarbG < MinCarbG;
        var carbG = Math.Max(MinCarbG, rawCarbG);

        var notes = new List<string>
        {
            isTrainingDay
                ? $"Ngày tập: đã cộng +{TrainingDayWaterBonusMl} ml nước (ACSM 2007) và +{trainingBonus:0} kcal năng lượng luyện tập."
                : "Ngày nghỉ: áp dụng lượng nước nền hằng ngày (EFSA 2010)."
        };

        if (calorieFloorApplied)
        {
            notes.Add($"Đã áp dụng sàn calo an toàn {floorKcal:0} kcal/ngày theo NHLBI (1998).");
        }

        if (bmiClampApplied)
        {
            notes.Add($"BMI ≥ 30: đã áp dụng cân nặng hiệu chỉnh ({macroWeight:0.0} kg) khi tính Protein và Chất béo theo USDA DGA.");
        }

        if (carbFloorApplied)
        {
            var macroSumKcal = (proteinG * 4m) + (carbG * 4m) + (fatG * 9m);
            notes.Add($"Đã áp dụng sàn Carbohydrate tối thiểu 100 g/ngày nên tổng năng lượng quy đổi từ macro ({macroSumKcal:0} kcal) có thể nhỉnh hơn nhẹ so với mục tiêu {targetKcal:0} kcal.");
        }

        notes.Add("Kết quả tính toán mang tính tham khảo khoa học tất định, không thay thế tư vấn y khoa chuyên sâu.");

        return new NutritionTargetResult(
            Bmi: bodyMetrics.Bmi,
            ReeKcal: bodyMetrics.ReeKcal,
            TdeeKcal: bodyMetrics.TdeeKcal,
            Pal: pal,
            IsTrainingDay: isTrainingDay,
            IsUnder18: false,
            Goal: goal,
            TargetKcal: targetKcal,
            ProteinG: proteinG,
            CarbG: carbG,
            FatG: fatG,
            BaseWaterMl: baseWaterMl,
            WaterMl: waterMl,
            BmiAdjustedClampApplied: bmiClampApplied,
            AdjustedMacroWeightKg: Math.Round(macroWeight, 2, MidpointRounding.AwayFromZero),
            CalorieFloorApplied: calorieFloorApplied,
            CarbFloorApplied: carbFloorApplied,
            WeeklyActivityNoteVi: AdultWeeklyActivityNoteVi,
            GuidanceVi: string.Join(" ", notes),
            FormulaVersion: FormulaVersion,
            Sources: NineStandardSources);
    }
}

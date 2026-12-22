using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;

namespace SmartFitness.Core.Rules;

public sealed record BodyMetricsResult(
    decimal Bmi,
    decimal? ReeKcal,
    decimal? TdeeKcal,
    bool IsUnder18,
    string FormulaVersion);

/// <summary>
/// Tính toán chỉ số BMI, REE (Mifflin-St Jeor) và TDEE (PAL FAO 2004).
/// Tuân thủ BR-06: hội viên dưới 18 tuổi không tự động tính REE/TDEE.
/// </summary>
public static class BodyMetricsCalculator
{
    public const string FormulaVersionV1 = "mifflin-st-jeor-fao2004-v1";
    public const decimal MinHeightCm = 0m;
    public const decimal MaxHeightCm = 260m;
    public const decimal MinWeightKg = 0m;
    public const decimal MaxWeightKg = 350m;

    public static int CalculateAgeYears(DateOnly dob, DateOnly today)
    {
        if (dob > today)
        {
            throw new DomainException(
                "INVALID_DATE_OF_BIRTH",
                "Ngày sinh không được lớn hơn ngày hiện tại.",
                400);
        }

        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age))
        {
            age--;
        }

        return age;
    }

    public static void ValidateHeightWeight(decimal? heightCm, decimal? weightKg)
    {
        if (heightCm.HasValue && (heightCm.Value <= MinHeightCm || heightCm.Value > MaxHeightCm))
        {
            throw new DomainException(
                "INVALID_BODY_METRICS",
                "Chiều cao phải lớn hơn 0 cm và không vượt quá 260 cm.",
                400);
        }

        if (weightKg.HasValue && (weightKg.Value <= MinWeightKg || weightKg.Value > MaxWeightKg))
        {
            throw new DomainException(
                "INVALID_BODY_METRICS",
                "Cân nặng phải lớn hơn 0 kg và không vượt quá 350 kg.",
                400);
        }
    }

    public static BodyMetricsResult Calculate(
        DateOnly? dob,
        Gender? gender,
        decimal heightCm,
        decimal weightKg,
        ActivityLevel activityLevel,
        DateOnly today)
    {
        if (heightCm <= MinHeightCm || heightCm > MaxHeightCm)
        {
            throw new DomainException(
                "INVALID_BODY_METRICS",
                "Chiều cao phải lớn hơn 0 cm và không vượt quá 260 cm.",
                400);
        }

        if (weightKg <= MinWeightKg || weightKg > MaxWeightKg)
        {
            throw new DomainException(
                "INVALID_BODY_METRICS",
                "Cân nặng phải lớn hơn 0 kg và không vượt quá 350 kg.",
                400);
        }

        var heightM = heightCm / 100m;
        var bmi = Math.Round(weightKg / (heightM * heightM), 1, MidpointRounding.AwayFromZero);

        if (!dob.HasValue)
        {
            return new BodyMetricsResult(
                Bmi: bmi,
                ReeKcal: null,
                TdeeKcal: null,
                IsUnder18: false,
                FormulaVersion: FormulaVersionV1);
        }

        var ageYears = CalculateAgeYears(dob.Value, today);
        if (ageYears < 18)
        {
            // BR-06: Dưới 18 tuổi tuyệt đối không tự động tính REE/TDEE.
            return new BodyMetricsResult(
                Bmi: bmi,
                ReeKcal: null,
                TdeeKcal: null,
                IsUnder18: true,
                FormulaVersion: FormulaVersionV1);
        }

        if (!gender.HasValue)
        {
            return new BodyMetricsResult(
                Bmi: bmi,
                ReeKcal: null,
                TdeeKcal: null,
                IsUnder18: false,
                FormulaVersion: FormulaVersionV1);
        }

        var genderOffset = gender.Value switch
        {
            Gender.Male => 5m,
            Gender.Female => -161m,
            Gender.Other => -78m,
            _ => -78m
        };

        var reeRaw = (10m * weightKg) + (6.25m * heightCm) - (5m * ageYears) + genderOffset;
        var ree = Math.Round(reeRaw, 0, MidpointRounding.AwayFromZero);

        var pal = activityLevel switch
        {
            ActivityLevel.Sedentary => 1.55m,
            ActivityLevel.Moderate => 1.80m,
            ActivityLevel.Active => 2.10m,
            _ => 1.55m
        };

        var tdee = Math.Round(ree * pal, 0, MidpointRounding.AwayFromZero);

        return new BodyMetricsResult(
            Bmi: bmi,
            ReeKcal: ree,
            TdeeKcal: tdee,
            IsUnder18: false,
            FormulaVersion: FormulaVersionV1);
    }
}

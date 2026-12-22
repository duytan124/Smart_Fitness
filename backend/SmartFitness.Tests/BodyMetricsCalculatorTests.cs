using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using Xunit;

namespace SmartFitness.Tests;

public class BodyMetricsCalculatorTests
{
    [Fact]
    public void Calculate_Under18_ReturnsNullReeTdeeAndSetsIsUnder18()
    {
        var today = new DateOnly(2026, 12, 22);
        var dob = new DateOnly(2008, 12, 23); // 17 tuổi (còn 1 ngày nữa đủ 18)

        var result = BodyMetricsCalculator.Calculate(
            dob: dob,
            gender: Gender.Male,
            heightCm: 175m,
            weightKg: 68m,
            activityLevel: ActivityLevel.Moderate,
            today: today);

        Assert.True(result.IsUnder18);
        Assert.Null(result.ReeKcal);
        Assert.Null(result.TdeeKcal);
        Assert.Equal(22.2m, result.Bmi);
        Assert.Equal(BodyMetricsCalculator.FormulaVersionV1, result.FormulaVersion);
    }

    [Fact]
    public void Calculate_Exactly18OnBirthday_ComputesMaleReeAndTdee()
    {
        var today = new DateOnly(2026, 12, 22);
        var dob = new DateOnly(2008, 12, 22); // Đúng sinh nhật 18 tuổi

        // Nam, 18 tuổi, 175cm, 70kg -> REE = 10*70 + 6.25*175 - 5*18 + 5 = 700 + 1093.75 - 90 + 5 = 1708.75 -> 1709
        // Moderate PAL = 1.80 -> TDEE = 1709 * 1.80 = 3076.2 -> 3076
        var result = BodyMetricsCalculator.Calculate(
            dob: dob,
            gender: Gender.Male,
            heightCm: 175m,
            weightKg: 70m,
            activityLevel: ActivityLevel.Moderate,
            today: today);

        Assert.False(result.IsUnder18);
        Assert.Equal(22.9m, result.Bmi);
        Assert.Equal(1709m, result.ReeKcal);
        Assert.Equal(3076m, result.TdeeKcal);
    }

    [Fact]
    public void Calculate_AdultFemale_ComputesAccurateMifflinStJeorAndSedentaryTdee()
    {
        var today = new DateOnly(2026, 12, 22);
        var dob = new DateOnly(1996, 5, 10); // 30 tuổi

        // Nữ, 30 tuổi, 160cm, 55kg -> REE = 550 + 1000 - 150 - 161 = 1239
        // Sedentary PAL = 1.55 -> TDEE = 1239 * 1.55 = 1920.45 -> 1920
        var result = BodyMetricsCalculator.Calculate(
            dob: dob,
            gender: Gender.Female,
            heightCm: 160m,
            weightKg: 55m,
            activityLevel: ActivityLevel.Sedentary,
            today: today);

        Assert.False(result.IsUnder18);
        Assert.Equal(21.5m, result.Bmi);
        Assert.Equal(1239m, result.ReeKcal);
        Assert.Equal(1920m, result.TdeeKcal);
    }

    [Fact]
    public void Calculate_AdultOtherGender_ComputesAverageOffsetAndActiveTdee()
    {
        var today = new DateOnly(2026, 12, 22);
        var dob = new DateOnly(2000, 1, 1); // 26 tuổi

        // Other (-78), 26 tuổi, 170cm, 65kg -> REE = 650 + 1062.5 - 130 - 78 = 1504.5 -> 1505
        // Active PAL = 2.10 -> TDEE = 1505 * 2.10 = 3160.5 -> 3161
        var result = BodyMetricsCalculator.Calculate(
            dob: dob,
            gender: Gender.Other,
            heightCm: 170m,
            weightKg: 65m,
            activityLevel: ActivityLevel.Active,
            today: today);

        Assert.False(result.IsUnder18);
        Assert.Equal(1505m, result.ReeKcal);
        Assert.Equal(3161m, result.TdeeKcal);
    }

    [Fact]
    public void Calculate_MissingDobOrGender_ReturnsBmiOnly()
    {
        var today = new DateOnly(2026, 12, 22);

        var noDob = BodyMetricsCalculator.Calculate(null, Gender.Male, 180m, 81m, ActivityLevel.Active, today);
        Assert.False(noDob.IsUnder18);
        Assert.Equal(25.0m, noDob.Bmi);
        Assert.Null(noDob.ReeKcal);
        Assert.Null(noDob.TdeeKcal);

        var noGender = BodyMetricsCalculator.Calculate(
            new DateOnly(1995, 1, 1),
            null,
            180m,
            81m,
            ActivityLevel.Active,
            today);
        Assert.False(noGender.IsUnder18);
        Assert.Equal(25.0m, noGender.Bmi);
        Assert.Null(noGender.ReeKcal);
        Assert.Null(noGender.TdeeKcal);
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(-170, 60)]
    [InlineData(261, 60)]
    [InlineData(170, 0)]
    [InlineData(170, -5)]
    [InlineData(170, 351)]
    public void Calculate_InvalidHeightOrWeight_ThrowsDomainException400(decimal heightCm, decimal weightKg)
    {
        var ex = Assert.Throws<DomainException>(() =>
            BodyMetricsCalculator.Calculate(
                new DateOnly(1995, 1, 1),
                Gender.Male,
                heightCm,
                weightKg,
                ActivityLevel.Sedentary,
                new DateOnly(2026, 12, 22)));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_BODY_METRICS", ex.Code);
    }

    [Fact]
    public void CalculateAgeYears_LeapYearBirthday_AdjustsCorrectly()
    {
        var dob = new DateOnly(2008, 2, 29);

        Assert.Equal(17, BodyMetricsCalculator.CalculateAgeYears(dob, new DateOnly(2026, 2, 28)));
        Assert.Equal(18, BodyMetricsCalculator.CalculateAgeYears(dob, new DateOnly(2026, 3, 1)));
    }
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Nutrition;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class NutritionServiceTests
{
    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"nutrition_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static NutritionService CreateService(SmartFitnessDbContext db)
    {
        var eventLogService = new EventLogService(db);
        return new NutritionService(db, eventLogService);
    }

    private static async Task<User> SeedMemberAsync(
        SmartFitnessDbContext db,
        DateOnly? dob,
        Gender? gender,
        decimal? heightCm,
        decimal? weightKg,
        ActivityLevel activityLevel = ActivityLevel.Sedentary,
        FitnessGoal goal = FitnessGoal.Maintain)
    {
        var nowUtc = VietnamTime.NowUtc;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = $"member-{Guid.NewGuid():N}@test.local",
            FullName = "Hội viên Dinh Dưỡng",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.Add(user);

        if (heightCm.HasValue || weightKg.HasValue || dob.HasValue || gender.HasValue)
        {
            db.MemberProfiles.Add(new MemberProfile
            {
                UserId = user.Id,
                DateOfBirth = dob,
                Gender = gender,
                HeightCm = heightCm,
                WeightKg = weightKg,
                ActivityLevel = activityLevel,
                Goal = goal,
                UpdatedAt = nowUtc
            });
        }

        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Under18_DisablesAutoCaloriesAndMacros_KeepsWaterAndNineSources()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;
        var teenDob = today.AddYears(-16);

        var teen = await SeedMemberAsync(
            db,
            dob: teenDob,
            gender: Gender.Female,
            heightCm: 162m,
            weightKg: 52m,
            activityLevel: ActivityLevel.Moderate,
            goal: FitnessGoal.LoseFat);

        var target = await service.GetOrCreateDailyTargetAsync(teen.Id, today, isTrainingDayOverride: true, null);

        Assert.True(target.IsUnder18);
        Assert.Null(target.TargetKcal);
        Assert.Null(target.ProteinG);
        Assert.Null(target.CarbG);
        Assert.Null(target.FatG);
        Assert.False(target.BmiAdjustedClampApplied);
        Assert.Equal(2500, target.WaterMl); // 2000 (Nữ) + 500 (ngày tập)
        Assert.Equal(NutritionTargetCalculator.FormulaVersion, target.FormulaVersion);
        Assert.Equal(9, target.Sources.Count);
        Assert.Contains("dưới 18 tuổi", target.GuidanceVi, StringComparison.OrdinalIgnoreCase);

        var summary = await service.GetDailySummaryAsync(teen.Id, today);
        Assert.Null(summary.Percentages.KcalPercent);
        Assert.Null(summary.Percentages.ProteinPercent);
        Assert.Null(summary.Percentages.CarbPercent);
        Assert.Null(summary.Percentages.FatPercent);
    }

    [Fact]
    public void Calculator_EnforcesSafeCalorieFloors_Female1200_Male1500()
    {
        var today = new DateOnly(2026, 12, 22);

        // Nữ nhỏ cân, ít vận động, giảm mỡ => TDEE < 1700 => trừ 500 bị kẹp về 1200 kcal
        var female = NutritionTargetCalculator.Calculate(
            dob: new DateOnly(1996, 5, 10),
            gender: Gender.Female,
            heightCm: 150m,
            weightKg: 42m,
            activityLevel: ActivityLevel.Sedentary,
            goal: FitnessGoal.LoseFat,
            isTrainingDay: false,
            today: today);

        Assert.False(female.IsUnder18);
        Assert.True(female.CalorieFloorApplied);
        Assert.Equal(1200m, female.TargetKcal);

        // Nam nhỏ cân, ít vận động, giảm mỡ => TDEE < 2000 => trừ 500 bị kẹp về 1500 kcal
        var male = NutritionTargetCalculator.Calculate(
            dob: new DateOnly(1996, 5, 10),
            gender: Gender.Male,
            heightCm: 155m,
            weightKg: 46m,
            activityLevel: ActivityLevel.Sedentary,
            goal: FitnessGoal.LoseFat,
            isTrainingDay: false,
            today: today);

        Assert.False(male.IsUnder18);
        Assert.True(male.CalorieFloorApplied);
        Assert.Equal(1500m, male.TargetKcal);
    }

    [Fact]
    public void Calculator_BmiAtOrAbove30_AppliesAdjustedBodyWeightClamp()
    {
        var today = new DateOnly(2026, 12, 22);
        const decimal heightCm = 170m;
        const decimal weightKg = 100m; // BMI ~ 34.6

        var result = NutritionTargetCalculator.Calculate(
            dob: new DateOnly(1990, 1, 1),
            gender: Gender.Male,
            heightCm: heightCm,
            weightKg: weightKg,
            activityLevel: ActivityLevel.Sedentary,
            goal: FitnessGoal.LoseFat,
            isTrainingDay: false,
            today: today);

        Assert.True(result.Bmi >= 30m);
        Assert.True(result.BmiAdjustedClampApplied);
        Assert.NotNull(result.AdjustedMacroWeightKg);
        Assert.True(result.AdjustedMacroWeightKg < weightKg);

        var idealWeight = 25m * 1.7m * 1.7m; // 72.25
        var expectedAdjusted = idealWeight + (0.25m * (weightKg - idealWeight)); // 79.1875
        Assert.Equal(Math.Round(expectedAdjusted, 2, MidpointRounding.AwayFromZero), result.AdjustedMacroWeightKg);
        Assert.Equal(Math.Round(expectedAdjusted * 2.0m, 0, MidpointRounding.AwayFromZero), result.ProteinG);
    }

    [Fact]
    public async Task SourcesJson_PersistsAllNineCanonicalSources()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;

        var member = await SeedMemberAsync(
            db,
            dob: today.AddYears(-26),
            gender: Gender.Male,
            heightCm: 175m,
            weightKg: 72m,
            activityLevel: ActivityLevel.Moderate,
            goal: FitnessGoal.GainMuscle);

        await service.GetOrCreateDailyTargetAsync(member.Id, today, isTrainingDayOverride: false, null);

        var stored = await db.DailyNutritionTargets.SingleAsync(t => t.MemberId == member.Id && t.TargetDate == today);
        Assert.Equal("tbd06-9sources-v1", stored.FormulaVersion);

        using var doc = JsonDocument.Parse(stored.SourcesJson);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
        Assert.Equal(9, doc.RootElement.GetArrayLength());

        var codes = doc.RootElement.EnumerateArray()
            .Select(el => el.GetProperty("code").GetString() ?? string.Empty)
            .ToList();

        Assert.Equal(
            NutritionTargetCalculator.NineStandardSources.Select(s => s.Code).ToList(),
            codes);
    }

    [Fact]
    public async Task ChangingProfileGoal_DoesNotOverwriteYesterdaySnapshot_AndRejectsPastDayTypeUpdate()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;
        var yesterday = today.AddDays(-1);

        var member = await SeedMemberAsync(
            db,
            dob: today.AddYears(-28),
            gender: Gender.Male,
            heightCm: 176m,
            weightKg: 75m,
            activityLevel: ActivityLevel.Moderate,
            goal: FitnessGoal.LoseFat);

        var yesterdayBefore = await service.GetOrCreateDailyTargetAsync(
            member.Id,
            yesterday,
            isTrainingDayOverride: false,
            ipAddress: null);

        Assert.Equal(nameof(FitnessGoal.LoseFat), yesterdayBefore.GoalSnapshot);

        // Thay đổi mục tiêu hồ sơ sang GainMuscle
        var profile = await db.MemberProfiles.SingleAsync(p => p.UserId == member.Id);
        profile.Goal = FitnessGoal.GainMuscle;
        await db.SaveChangesAsync();

        // Đọc lại ngày hôm qua: vẫn giữ nguyên snapshot cũ (BR-23)
        var yesterdayAfter = await service.GetOrCreateDailyTargetAsync(
            member.Id,
            yesterday,
            isTrainingDayOverride: true, // cố gắng ghi đè vẫn không đổi snapshot cũ
            ipAddress: null);

        Assert.Equal(yesterdayBefore.Id, yesterdayAfter.Id);
        Assert.Equal(nameof(FitnessGoal.LoseFat), yesterdayAfter.GoalSnapshot);
        Assert.Equal(yesterdayBefore.TargetKcal, yesterdayAfter.TargetKcal);
        Assert.Equal(yesterdayBefore.IsTrainingDay, yesterdayAfter.IsTrainingDay);
        Assert.Equal(yesterdayBefore.WaterMl, yesterdayAfter.WaterMl);

        // Ngày hôm nay mới được tạo sẽ nhận mục tiêu mới GainMuscle
        var todayTarget = await service.GetOrCreateDailyTargetAsync(member.Id, today, false, null);
        Assert.Equal(nameof(FitnessGoal.GainMuscle), todayTarget.GoalSnapshot);
        Assert.NotEqual(yesterdayAfter.TargetKcal, todayTarget.TargetKcal);

        // Cố tình cập nhật day-type cho ngày hôm qua => 400
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateTodayDayTypeAsync(
                member.Id,
                new UpdateDayTypeRequest(IsTrainingDay: true, Date: yesterday),
                ipAddress: null));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("PAST_DATE_TARGET_IMMUTABLE", ex.Code);
    }

    [Fact]
    public async Task SnackMealType_RejectsNonSnackFood_AndAllowsValidSnackWithServerMacros()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;

        var member = await SeedMemberAsync(
            db,
            dob: today.AddYears(-25),
            gender: Gender.Female,
            heightCm: 160m,
            weightKg: 54m);

        var mainDish = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "PHO_BO",
            Name = "Phở bò tái",
            ServingUnit = "tô",
            Calories = 450m,
            ProteinG = 28m,
            CarbG = 58m,
            FatG = 11m,
            IsSnackAllowed = false,
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc
        };
        var snack = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "SUA_CHUA",
            Name = "Sữa chua Hy Lạp không đường",
            ServingUnit = "hũ 100g",
            Calories = 95m,
            ProteinG = 10.2m,
            CarbG = 4.1m,
            FatG = 4.0m,
            IsSnackAllowed = true,
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc
        };
        db.FoodItems.AddRange(mainDish, snack);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.LogIntakeAsync(
                member.Id,
                new LogIntakeRequest(today, nameof(MealType.Snack), mainDish.Id, 1m),
                ipAddress: null));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("SNACK_FOOD_NOT_ALLOWED", ex.Code);

        var logged = await service.LogIntakeAsync(
            member.Id,
            new LogIntakeRequest(today, "Snack", snack.Id, 1.5m),
            ipAddress: null);

        Assert.Equal(142.5m, logged.Kcal);
        Assert.Equal(15.3m, logged.ProteinG);
        Assert.Equal(6.2m, logged.CarbG); // 4.1 * 1.5 = 6.15 -> AwayFromZero 6.2
        Assert.Equal(6.0m, logged.FatG);
        Assert.Equal("Bữa phụ", logged.MealTypeLabel);
    }

    [Fact]
    public async Task TrainingDay_Adds500MlWaterComparedToRestDay()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;

        var member = await SeedMemberAsync(
            db,
            dob: today.AddYears(-30),
            gender: Gender.Male,
            heightCm: 178m,
            weightKg: 76m,
            activityLevel: ActivityLevel.Moderate,
            goal: FitnessGoal.Maintain);

        var restDay = await service.UpdateTodayDayTypeAsync(
            member.Id,
            new UpdateDayTypeRequest(IsTrainingDay: false),
            ipAddress: null);

        var trainingDay = await service.UpdateTodayDayTypeAsync(
            member.Id,
            new UpdateDayTypeRequest(IsTrainingDay: true),
            ipAddress: null);

        Assert.Equal(2500, restDay.WaterMl);
        Assert.Equal(3000, trainingDay.WaterMl);
        Assert.Equal(500, trainingDay.WaterMl - restDay.WaterMl);
        Assert.True(trainingDay.TargetKcal > restDay.TargetKcal);
    }

    [Fact]
    public void AdultMissingDobOrGender_ReturnsNullTargetsWithGuidance()
    {
        var today = new DateOnly(2026, 12, 22);

        var missingDob = NutritionTargetCalculator.Calculate(
            dob: null,
            gender: Gender.Male,
            heightCm: 175m,
            weightKg: 70m,
            activityLevel: ActivityLevel.Moderate,
            goal: FitnessGoal.Maintain,
            isTrainingDay: false,
            today: today);

        Assert.False(missingDob.IsUnder18);
        Assert.Null(missingDob.TargetKcal);
        Assert.Null(missingDob.ProteinG);
        Assert.Equal(2500, missingDob.WaterMl);
        Assert.Contains("ngày sinh", missingDob.GuidanceVi, StringComparison.OrdinalIgnoreCase);

        var missingGender = NutritionTargetCalculator.Calculate(
            dob: new DateOnly(1995, 3, 15),
            gender: null,
            heightCm: 170m,
            weightKg: 65m,
            activityLevel: ActivityLevel.Sedentary,
            goal: FitnessGoal.Maintain,
            isTrainingDay: false,
            today: today);

        Assert.False(missingGender.IsUnder18);
        Assert.Null(missingGender.TargetKcal);
        Assert.Contains("giới tính", missingGender.GuidanceVi, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeleteIntake_RejectsOtherMember_AndSummaryHandlesIncompleteProfile()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;

        var owner = await SeedMemberAsync(db, null, null, null, null);
        var other = await SeedMemberAsync(db, today.AddYears(-24), Gender.Male, 172m, 68m);

        var summaryIncomplete = await service.GetDailySummaryAsync(owner.Id, today);
        Assert.False(summaryIncomplete.IsProfileComplete);
        Assert.Null(summaryIncomplete.Target);
        Assert.NotNull(summaryIncomplete.PromptMessageVi);

        var food = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "COM_GA",
            Name = "Cơm ức gà",
            ServingUnit = "phần",
            Calories = 520m,
            ProteinG = 40m,
            CarbG = 55m,
            FatG = 12m,
            IsSnackAllowed = false,
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc
        };
        db.FoodItems.Add(food);
        await db.SaveChangesAsync();

        var logged = await service.LogIntakeAsync(
            owner.Id,
            new LogIntakeRequest(today, nameof(MealType.Lunch), food.Id, 1m),
            ipAddress: null);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.DeleteIntakeAsync(other.Id, logged.Id, ipAddress: null));
        Assert.Equal(403, ex.StatusCode);

        await service.DeleteIntakeAsync(owner.Id, logged.Id, ipAddress: null);
        var afterDelete = await service.GetDailySummaryAsync(owner.Id, today);
        Assert.Empty(afterDelete.IntakeLogs);
    }

    [Fact]
    public async Task ThreeSnackSlots_AndUpdateIntake_EnforceBr23OwnershipAndRecalculateMacros()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);
        var today = VietnamTime.Today;

        var owner = await SeedMemberAsync(db, today.AddYears(-26), Gender.Male, 175m, 70m);
        var other = await SeedMemberAsync(db, today.AddYears(-25), Gender.Female, 162m, 55m);

        var mainDish = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "PHO_BO_TEST",
            Name = "Phở bò tái",
            ServingUnit = "1 tô",
            Calories = 430m,
            ProteinG = 26m,
            CarbG = 56m,
            FatG = 10.5m,
            IsSnackAllowed = false,
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc
        };
        var snackA = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "TRUNG_CUT_TEST",
            Name = "Trứng cút luộc",
            ServingUnit = "8 quả",
            Calories = 130m,
            ProteinG = 10.5m,
            CarbG = 0.8m,
            FatG = 9.0m,
            IsSnackAllowed = true,
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc
        };
        var snackB = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "CHUOI_TEST",
            Name = "Chuối tiêu chín",
            ServingUnit = "2 quả",
            Calories = 175m,
            ProteinG = 2.2m,
            CarbG = 44.0m,
            FatG = 0.6m,
            IsSnackAllowed = true,
            IsActive = true,
            CreatedAt = VietnamTime.NowUtc
        };
        db.FoodItems.AddRange(mainDish, snackA, snackB);
        await db.SaveChangesAsync();

        // BR-23 áp dụng cho cả Phụ sáng và Phụ tối
        var exMorning = await Assert.ThrowsAsync<DomainException>(() =>
            service.LogIntakeAsync(
                owner.Id,
                new LogIntakeRequest(today, nameof(MealType.MorningSnack), mainDish.Id, 1m),
                ipAddress: null));
        Assert.Equal("SNACK_FOOD_NOT_ALLOWED", exMorning.Code);

        var exEvening = await Assert.ThrowsAsync<DomainException>(() =>
            service.LogIntakeAsync(
                owner.Id,
                new LogIntakeRequest(today, nameof(MealType.EveningSnack), mainDish.Id, 1m),
                ipAddress: null));
        Assert.Equal("SNACK_FOOD_NOT_ALLOWED", exEvening.Code);

        // Ghi nhận hợp lệ cả 3 bữa phụ
        var morningLog = await service.LogIntakeAsync(
            owner.Id,
            new LogIntakeRequest(today, nameof(MealType.MorningSnack), snackA.Id, 1m),
            ipAddress: null);
        var afternoonLog = await service.LogIntakeAsync(
            owner.Id,
            new LogIntakeRequest(today, nameof(MealType.Snack), snackB.Id, 1m),
            ipAddress: null);
        var eveningLog = await service.LogIntakeAsync(
            owner.Id,
            new LogIntakeRequest(today, nameof(MealType.EveningSnack), snackA.Id, 0.5m),
            ipAddress: null);

        Assert.Equal("Phụ sáng", morningLog.MealTypeLabel);
        Assert.Equal("Bữa phụ", afternoonLog.MealTypeLabel);
        Assert.Equal("Phụ tối", eveningLog.MealTypeLabel);
        Assert.Equal(65m, eveningLog.Kcal);

        // Cập nhật khẩu phần & đổi món (PATCH)
        var updatedServings = await service.UpdateIntakeAsync(
            owner.Id,
            morningLog.Id,
            new UpdateIntakeRequest(Servings: 1.5m),
            ipAddress: null);
        Assert.Equal(1.5m, updatedServings.Servings);
        Assert.Equal(195m, updatedServings.Kcal);
        Assert.Equal(15.8m, updatedServings.ProteinG);

        var swappedFood = await service.UpdateIntakeAsync(
            owner.Id,
            morningLog.Id,
            new UpdateIntakeRequest(FoodItemId: snackB.Id, Servings: 2m),
            ipAddress: null);
        Assert.Equal(snackB.Id, swappedFood.FoodItemId);
        Assert.Equal(350m, swappedFood.Kcal);

        // Không cho phép đổi bữa phụ sang món không thuộc danh sách phụ
        var exSwap = await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateIntakeAsync(
                owner.Id,
                morningLog.Id,
                new UpdateIntakeRequest(FoodItemId: mainDish.Id),
                ipAddress: null));
        Assert.Equal("SNACK_FOOD_NOT_ALLOWED", exSwap.Code);

        // Không cho phép hội viên khác sửa
        var exForbidden = await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateIntakeAsync(
                other.Id,
                morningLog.Id,
                new UpdateIntakeRequest(Servings: 2m),
                ipAddress: null));
        Assert.Equal(403, exForbidden.StatusCode);
    }
}

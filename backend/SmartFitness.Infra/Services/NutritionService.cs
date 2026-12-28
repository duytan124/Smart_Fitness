using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Nutrition;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed class NutritionService(
    SmartFitnessDbContext dbContext,
    IEventLogService eventLogService) : INutritionService
{
    private const decimal MaxServings = 20m;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public async Task<DailyNutritionTargetDto> GetOrCreateDailyTargetAsync(
        Guid memberId,
        DateOnly date,
        bool? isTrainingDayOverride,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var existing = await dbContext.DailyNutritionTargets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.MemberId == memberId && t.TargetDate == date, ct);

        if (existing is not null)
        {
            // BR-23: Bản chụp mục tiêu đã tạo theo ngày là bất biến, tuyệt đối không ghi đè.
            return MapTargetDto(existing, VietnamTime.Today);
        }

        var profile = await RequireCompleteBodyProfileAsync(memberId, ct);
        var today = VietnamTime.Today;
        var isTrainingDay = isTrainingDayOverride ?? await DetectTrainingDayAsync(memberId, date, ct);

        var calc = NutritionTargetCalculator.Calculate(
            dob: profile.DateOfBirth,
            gender: profile.Gender,
            heightCm: profile.HeightCm!.Value,
            weightKg: profile.WeightKg!.Value,
            activityLevel: profile.ActivityLevel,
            goal: profile.Goal,
            isTrainingDay: isTrainingDay,
            today: today);

        var entity = new DailyNutritionTarget
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            TargetDate = date,
            IsTrainingDay = calc.IsTrainingDay,
            IsUnder18 = calc.IsUnder18,
            Pal = calc.Pal,
            GoalSnapshot = calc.Goal,
            TargetKcal = calc.TargetKcal,
            ProteinG = calc.ProteinG,
            CarbG = calc.CarbG,
            FatG = calc.FatG,
            WaterMl = calc.WaterMl,
            BmiAdjustedClampApplied = calc.BmiAdjustedClampApplied,
            FormulaVersion = calc.FormulaVersion,
            SourcesJson = JsonSerializer.Serialize(calc.Sources, JsonOptions),
            CreatedAt = VietnamTime.NowUtc
        };

        dbContext.DailyNutritionTargets.Add(entity);
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(entity).State = EntityState.Detached;
            var raced = await dbContext.DailyNutritionTargets
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.MemberId == memberId && t.TargetDate == date, ct);

            if (raced is not null)
            {
                return MapTargetDto(raced, today);
            }

            throw;
        }

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            action: "nutrition.target.created",
            entity: "daily_nutrition_targets",
            entityId: entity.Id.ToString(),
            metadata: new
            {
                targetDate = entity.TargetDate.ToString("yyyy-MM-dd"),
                entity.IsTrainingDay,
                entity.IsUnder18,
                goalSnapshot = entity.GoalSnapshot.ToString(),
                entity.TargetKcal,
                entity.WaterMl,
                entity.FormulaVersion
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapTargetDto(entity, today, calc.WeeklyActivityNoteVi, calc.GuidanceVi);
    }

    public async Task<DailyNutritionTargetDto> UpdateTodayDayTypeAsync(
        Guid memberId,
        UpdateDayTypeRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var today = VietnamTime.Today;
        if (request.Date.HasValue && request.Date.Value != today)
        {
            throw new DomainException(
                "PAST_DATE_TARGET_IMMUTABLE",
                "Chỉ được phép thay đổi loại ngày (Ngày tập / Ngày nghỉ) cho ngày hôm nay. Bản chụp các ngày trước là bất biến.",
                400);
        }

        var profile = await RequireCompleteBodyProfileAsync(memberId, ct);
        var existing = await dbContext.DailyNutritionTargets
            .FirstOrDefaultAsync(t => t.MemberId == memberId && t.TargetDate == today, ct);

        // Giữ nguyên mục tiêu đã chụp của ngày hôm nay nếu bản ghi đã tồn tại (BR-23).
        var goalForToday = existing?.GoalSnapshot ?? profile.Goal;

        var calc = NutritionTargetCalculator.Calculate(
            dob: profile.DateOfBirth,
            gender: profile.Gender,
            heightCm: profile.HeightCm!.Value,
            weightKg: profile.WeightKg!.Value,
            activityLevel: profile.ActivityLevel,
            goal: goalForToday,
            isTrainingDay: request.IsTrainingDay,
            today: today);

        var serializedSources = JsonSerializer.Serialize(calc.Sources, JsonOptions);

        DailyNutritionTarget entity;
        if (existing is null)
        {
            entity = new DailyNutritionTarget
            {
                Id = Guid.NewGuid(),
                MemberId = memberId,
                TargetDate = today,
                IsTrainingDay = calc.IsTrainingDay,
                IsUnder18 = calc.IsUnder18,
                Pal = calc.Pal,
                GoalSnapshot = calc.Goal,
                TargetKcal = calc.TargetKcal,
                ProteinG = calc.ProteinG,
                CarbG = calc.CarbG,
                FatG = calc.FatG,
                WaterMl = calc.WaterMl,
                BmiAdjustedClampApplied = calc.BmiAdjustedClampApplied,
                FormulaVersion = calc.FormulaVersion,
                SourcesJson = serializedSources,
                CreatedAt = VietnamTime.NowUtc
            };
            dbContext.DailyNutritionTargets.Add(entity);
        }
        else
        {
            existing.IsTrainingDay = calc.IsTrainingDay;
            existing.IsUnder18 = calc.IsUnder18;
            existing.Pal = calc.Pal;
            existing.TargetKcal = calc.TargetKcal;
            existing.ProteinG = calc.ProteinG;
            existing.CarbG = calc.CarbG;
            existing.FatG = calc.FatG;
            existing.WaterMl = calc.WaterMl;
            existing.BmiAdjustedClampApplied = calc.BmiAdjustedClampApplied;
            existing.FormulaVersion = calc.FormulaVersion;
            existing.SourcesJson = serializedSources;
            entity = existing;
        }

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            action: "nutrition.target.day_type_updated",
            entity: "daily_nutrition_targets",
            entityId: entity.Id.ToString(),
            metadata: new
            {
                targetDate = entity.TargetDate.ToString("yyyy-MM-dd"),
                entity.IsTrainingDay,
                entity.IsUnder18,
                goalSnapshot = entity.GoalSnapshot.ToString(),
                entity.TargetKcal,
                entity.WaterMl,
                entity.FormulaVersion
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapTargetDto(entity, today, calc.WeeklyActivityNoteVi, calc.GuidanceVi);
    }

    public async Task<DailyIntakeLogDto> LogIntakeAsync(
        Guid memberId,
        LogIntakeRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (!NutritionLabels.TryParseMealType(request.MealType, out var mealType))
        {
            throw new DomainException(
                "INVALID_MEAL_TYPE",
                "Loại bữa ăn không hợp lệ (Breakfast, MorningSnack, Lunch, Snack, Dinner hoặc EveningSnack).",
                400);
        }

        if (request.FoodItemId == Guid.Empty)
        {
            throw new DomainException(
                "INVALID_FOOD_ITEM",
                "Vui lòng chọn món ăn hợp lệ từ danh mục thực phẩm.",
                400);
        }

        if (request.Servings <= 0m || request.Servings > MaxServings)
        {
            throw new DomainException(
                "INVALID_SERVINGS",
                "Số khẩu phần phải lớn hơn 0 và không vượt quá 20.",
                400);
        }

        var today = VietnamTime.Today;
        var logDate = request.LogDate ?? today;
        if (logDate > today)
        {
            throw new DomainException(
                "INVALID_LOG_DATE",
                "Không thể ghi nhận bữa ăn cho ngày trong tương lai.",
                400);
        }

        var food = await dbContext.FoodItems
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == request.FoodItemId && f.IsActive, ct);

        if (food is null)
        {
            throw new DomainException(
                "FOOD_ITEM_NOT_FOUND",
                "Không tìm thấy thực phẩm trong danh mục đang hoạt động.",
                404);
        }

        if (mealType.IsSnack() && !food.IsSnackAllowed)
        {
            throw new DomainException(
                "SNACK_FOOD_NOT_ALLOWED",
                "Bữa phụ chỉ được chọn từ danh sách món phụ sẵn có.",
                400);
        }

        var servings = Math.Round(request.Servings, 2, MidpointRounding.AwayFromZero);
        var kcal = Math.Round(food.Calories * servings, 1, MidpointRounding.AwayFromZero);
        var proteinG = Math.Round(food.ProteinG * servings, 1, MidpointRounding.AwayFromZero);
        var carbG = Math.Round(food.CarbG * servings, 1, MidpointRounding.AwayFromZero);
        var fatG = Math.Round(food.FatG * servings, 1, MidpointRounding.AwayFromZero);

        var entry = new DailyIntakeLog
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            LogDate = logDate,
            MealType = mealType,
            FoodItemId = food.Id,
            Servings = servings,
            Kcal = kcal,
            ProteinG = proteinG,
            CarbG = carbG,
            FatG = fatG,
            LoggedAt = VietnamTime.NowUtc
        };

        dbContext.DailyIntakeLogs.Add(entry);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            action: "nutrition.intake.logged",
            entity: "daily_intake_logs",
            entityId: entry.Id.ToString(),
            metadata: new
            {
                logDate = entry.LogDate.ToString("yyyy-MM-dd"),
                mealType = entry.MealType.ToString(),
                entry.FoodItemId,
                entry.Servings,
                entry.Kcal
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapIntakeDto(entry, food);
    }

    public async Task<DailyIntakeLogDto> UpdateIntakeAsync(
        Guid memberId,
        Guid logId,
        UpdateIntakeRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var entry = await dbContext.DailyIntakeLogs
            .FirstOrDefaultAsync(l => l.Id == logId, ct);

        if (entry is null)
        {
            throw new DomainException(
                "INTAKE_LOG_NOT_FOUND",
                "Không tìm thấy bản ghi bữa ăn cần cập nhật.",
                404);
        }

        if (entry.MemberId != memberId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền chỉnh sửa bản ghi bữa ăn của hội viên khác.",
                403);
        }

        var targetFoodId = request.FoodItemId ?? entry.FoodItemId;
        var targetServings = request.Servings ?? entry.Servings;

        if (targetFoodId == Guid.Empty)
        {
            throw new DomainException(
                "INVALID_FOOD_ITEM",
                "Vui lòng chọn món ăn hợp lệ từ danh mục thực phẩm.",
                400);
        }

        if (targetServings <= 0m || targetServings > MaxServings)
        {
            throw new DomainException(
                "INVALID_SERVINGS",
                "Số khẩu phần phải lớn hơn 0 và không vượt quá 20.",
                400);
        }

        var food = await dbContext.FoodItems
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == targetFoodId && f.IsActive, ct);

        if (food is null)
        {
            throw new DomainException(
                "FOOD_ITEM_NOT_FOUND",
                "Không tìm thấy thực phẩm trong danh mục đang hoạt động.",
                404);
        }

        if (entry.MealType.IsSnack() && !food.IsSnackAllowed)
        {
            throw new DomainException(
                "SNACK_FOOD_NOT_ALLOWED",
                "Bữa phụ chỉ được chọn từ danh sách món phụ sẵn có.",
                400);
        }

        var servings = Math.Round(targetServings, 2, MidpointRounding.AwayFromZero);
        entry.FoodItemId = food.Id;
        entry.Servings = servings;
        entry.Kcal = Math.Round(food.Calories * servings, 1, MidpointRounding.AwayFromZero);
        entry.ProteinG = Math.Round(food.ProteinG * servings, 1, MidpointRounding.AwayFromZero);
        entry.CarbG = Math.Round(food.CarbG * servings, 1, MidpointRounding.AwayFromZero);
        entry.FatG = Math.Round(food.FatG * servings, 1, MidpointRounding.AwayFromZero);

        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            action: "nutrition.intake.updated",
            entity: "daily_intake_logs",
            entityId: entry.Id.ToString(),
            metadata: new
            {
                logDate = entry.LogDate.ToString("yyyy-MM-dd"),
                mealType = entry.MealType.ToString(),
                entry.FoodItemId,
                entry.Servings,
                entry.Kcal
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapIntakeDto(entry, food);
    }

    public async Task DeleteIntakeAsync(
        Guid memberId,
        Guid logId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var entry = await dbContext.DailyIntakeLogs
            .FirstOrDefaultAsync(l => l.Id == logId, ct);

        if (entry is null)
        {
            throw new DomainException(
                "INTAKE_LOG_NOT_FOUND",
                "Không tìm thấy bản ghi bữa ăn cần xóa.",
                404);
        }

        if (entry.MemberId != memberId)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xóa bản ghi bữa ăn của hội viên khác.",
                403);
        }

        dbContext.DailyIntakeLogs.Remove(entry);
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            action: "nutrition.intake.deleted",
            entity: "daily_intake_logs",
            entityId: logId.ToString(),
            metadata: new
            {
                logDate = entry.LogDate.ToString("yyyy-MM-dd"),
                mealType = entry.MealType.ToString(),
                entry.FoodItemId
            },
            ipAddress: ipAddress,
            ct: ct);
    }

    public async Task<DailyNutritionSummaryDto> GetDailySummaryAsync(
        Guid memberId,
        DateOnly date,
        CancellationToken ct = default)
    {
        var today = VietnamTime.Today;
        DailyNutritionTargetDto? targetDto = null;
        string? promptMessageVi = null;

        var existingTarget = await dbContext.DailyNutritionTargets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.MemberId == memberId && t.TargetDate == date, ct);

        if (existingTarget is not null)
        {
            targetDto = MapTargetDto(existingTarget, today);
        }
        else
        {
            var profile = await dbContext.MemberProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == memberId, ct);

            if (profile?.HeightCm is > 0m && profile.WeightKg is > 0m)
            {
                targetDto = await GetOrCreateDailyTargetAsync(
                    memberId,
                    date,
                    isTrainingDayOverride: null,
                    ipAddress: null,
                    ct: ct);
            }
            else
            {
                promptMessageVi = "Vui lòng cập nhật chiều cao và cân nặng trong hồ sơ cá nhân để hệ thống tự động tính mục tiêu dinh dưỡng hằng ngày.";
            }
        }

        if (targetDto is not null && !targetDto.IsUnder18 && !targetDto.TargetKcal.HasValue)
        {
            promptMessageVi = targetDto.GuidanceVi;
        }

        var logs = await dbContext.DailyIntakeLogs
            .AsNoTracking()
            .Include(l => l.FoodItem)
            .Where(l => l.MemberId == memberId && l.LogDate == date)
            .OrderByDescending(l => l.LoggedAt)
            .ToListAsync(ct);

        var logDtos = logs
            .Select(l => MapIntakeDto(l, l.FoodItem))
            .ToList();

        var totals = new DailyIntakeTotalsDto(
            TotalKcal: Math.Round(logDtos.Sum(x => x.Kcal), 1, MidpointRounding.AwayFromZero),
            TotalProteinG: Math.Round(logDtos.Sum(x => x.ProteinG), 1, MidpointRounding.AwayFromZero),
            TotalCarbG: Math.Round(logDtos.Sum(x => x.CarbG), 1, MidpointRounding.AwayFromZero),
            TotalFatG: Math.Round(logDtos.Sum(x => x.FatG), 1, MidpointRounding.AwayFromZero));

        DailyIntakePercentagesDto percentages;
        if (targetDto is null || targetDto.IsUnder18 || !targetDto.TargetKcal.HasValue)
        {
            percentages = new DailyIntakePercentagesDto(null, null, null, null);
        }
        else
        {
            percentages = new DailyIntakePercentagesDto(
                KcalPercent: ComputePercent(totals.TotalKcal, targetDto.TargetKcal),
                ProteinPercent: ComputePercent(totals.TotalProteinG, targetDto.ProteinG),
                CarbPercent: ComputePercent(totals.TotalCarbG, targetDto.CarbG),
                FatPercent: ComputePercent(totals.TotalFatG, targetDto.FatG));
        }

        return new DailyNutritionSummaryDto(
            Date: date,
            IsToday: date == today,
            IsProfileComplete: targetDto is not null,
            PromptMessageVi: promptMessageVi,
            Target: targetDto,
            IntakeLogs: logDtos,
            Totals: totals,
            Percentages: percentages);
    }

    public async Task<DailyNutritionSummaryDto> GetMemberDailySummaryAsync(
        Guid memberId,
        DateOnly date,
        Guid requesterId,
        UserRole requesterRole,
        CancellationToken ct = default)
    {
        var allowed = requesterRole is UserRole.Admin or UserRole.PT
            || (requesterRole == UserRole.Member && requesterId == memberId);

        if (!allowed)
        {
            throw new DomainException(
                "FORBIDDEN",
                "Bạn không có quyền xem dữ liệu dinh dưỡng của hội viên khác.",
                403);
        }

        if (requesterRole == UserRole.PT)
        {
            await MemberAccessGuard.EnsurePtCanAccessMemberAsync(dbContext, requesterId, memberId, ct);
        }

        var memberExists = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == memberId && u.Role == UserRole.Member, ct);

        if (!memberExists)
        {
            throw new DomainException(
                "MEMBER_NOT_FOUND",
                "Không tìm thấy hồ sơ hội viên.",
                404);
        }

        return await GetDailySummaryAsync(memberId, date, ct);
    }

    private async Task<MemberProfile> RequireCompleteBodyProfileAsync(
        Guid memberId,
        CancellationToken ct)
    {
        var profile = await dbContext.MemberProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == memberId, ct);

        if (profile?.HeightCm is not > 0m || profile.WeightKg is not > 0m)
        {
            throw new DomainException(
                "PROFILE_INCOMPLETE_FOR_NUTRITION",
                "Vui lòng cập nhật đầy đủ chiều cao và cân nặng trong hồ sơ cá nhân trước khi tính mục tiêu dinh dưỡng.",
                400);
        }

        return profile;
    }

    private async Task<bool> DetectTrainingDayAsync(
        Guid memberId,
        DateOnly date,
        CancellationToken ct)
    {
        return await dbContext.WorkoutSessions
            .AsNoTracking()
            .AnyAsync(s => s.MemberId == memberId && s.VietnamDate == date, ct);
    }

    private static decimal? ComputePercent(decimal actual, decimal? target)
    {
        if (!target.HasValue || target.Value <= 0m)
        {
            return null;
        }

        return Math.Round((actual / target.Value) * 100m, 1, MidpointRounding.AwayFromZero);
    }

    private static DailyNutritionTargetDto MapTargetDto(
        DailyNutritionTarget entity,
        DateOnly today,
        string? weeklyNoteOverride = null,
        string? guidanceOverride = null)
    {
        var sources = DeserializeSources(entity.SourcesJson);
        var weeklyNote = weeklyNoteOverride ?? (entity.IsUnder18
            ? NutritionTargetCalculator.YouthWeeklyActivityNoteVi
            : NutritionTargetCalculator.AdultWeeklyActivityNoteVi);
        var guidance = guidanceOverride ?? BuildGuidanceFromSnapshot(entity);

        return new DailyNutritionTargetDto(
            Id: entity.Id,
            MemberId: entity.MemberId,
            TargetDate: entity.TargetDate,
            IsToday: entity.TargetDate == today,
            IsTrainingDay: entity.IsTrainingDay,
            IsUnder18: entity.IsUnder18,
            Pal: entity.Pal,
            GoalSnapshot: entity.GoalSnapshot.ToString(),
            GoalSnapshotLabel: entity.GoalSnapshot.ToVietnameseLabel(),
            TargetKcal: entity.TargetKcal,
            ProteinG: entity.ProteinG,
            CarbG: entity.CarbG,
            FatG: entity.FatG,
            WaterMl: entity.WaterMl,
            BmiAdjustedClampApplied: entity.BmiAdjustedClampApplied,
            FormulaVersion: entity.FormulaVersion,
            Sources: sources,
            WeeklyActivityNoteVi: weeklyNote,
            GuidanceVi: guidance,
            CreatedAt: entity.CreatedAt);
    }

    private static string BuildGuidanceFromSnapshot(DailyNutritionTarget entity)
    {
        if (entity.IsUnder18)
        {
            return "Hội viên dưới 18 tuổi (BR-06): hệ thống tắt tự động tính mục tiêu Calo và Macro để bảo đảm an toàn tăng trưởng. Vui lòng tham khảo ý kiến phụ huynh, bác sĩ hoặc chuyên gia dinh dưỡng nhi khoa để xây dựng chế độ ăn phù hợp. Định mức nước khuyến nghị vẫn được hiển thị để hỗ trợ bù nước hằng ngày.";
        }

        if (!entity.TargetKcal.HasValue)
        {
            return "Vui lòng cập nhật ngày sinh và giới tính trong hồ sơ cá nhân để hệ thống xác minh độ tuổi (BR-06) và tính mục tiêu Calo/Macro hằng ngày.";
        }

        var notes = new List<string>
        {
            entity.IsTrainingDay
                ? $"Ngày tập: đã cộng +{NutritionTargetCalculator.TrainingDayWaterBonusMl} ml nước (ACSM 2007) và năng lượng bù đắp tập luyện."
                : "Ngày nghỉ: áp dụng lượng nước nền hằng ngày (EFSA 2010)."
        };

        if (entity.BmiAdjustedClampApplied)
        {
            notes.Add("BMI ≥ 30: đã áp dụng cân nặng hiệu chỉnh khi tính Protein và Chất béo theo USDA DGA.");
        }

        if (entity.CarbG == NutritionTargetCalculator.MinCarbG
            && entity.ProteinG.HasValue
            && entity.FatG.HasValue)
        {
            var macroSumKcal = (entity.ProteinG.Value * 4m) + (entity.CarbG.Value * 4m) + (entity.FatG.Value * 9m);
            if (macroSumKcal > entity.TargetKcal.Value)
            {
                notes.Add($"Đã áp dụng sàn Carbohydrate tối thiểu 100 g/ngày nên tổng năng lượng quy đổi từ macro ({macroSumKcal:0} kcal) có thể nhỉnh hơn nhẹ so với mục tiêu {entity.TargetKcal.Value:0} kcal.");
            }
        }

        notes.Add("Bản chụp định mức theo ngày là bất biến (BR-23). Kết quả mang tính tham khảo khoa học tất định, không thay thế tư vấn y khoa chuyên sâu.");
        return string.Join(" ", notes);
    }

    private static IReadOnlyList<NutritionSourceDto> DeserializeSources(string? sourcesJson)
    {
        if (!string.IsNullOrWhiteSpace(sourcesJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<NutritionSourceDto>>(sourcesJson, JsonOptions);
                if (parsed is { Count: > 0 })
                {
                    return parsed;
                }
            }
            catch (JsonException)
            {
                // Fallback bên dưới bảo đảm luôn trả đủ 9 nguồn chuẩn khoa học (TBD-06).
            }
        }

        return NutritionTargetCalculator.NineStandardSources
            .Select(s => new NutritionSourceDto(s.Order, s.Code, s.Title, s.Reference))
            .ToList();
    }

    private static DailyIntakeLogDto MapIntakeDto(DailyIntakeLog log, FoodItem? food) =>
        new(
            Id: log.Id,
            MemberId: log.MemberId,
            LogDate: log.LogDate,
            MealType: log.MealType.ToString(),
            MealTypeLabel: log.MealType.ToVietnameseLabel(),
            FoodItemId: log.FoodItemId,
            FoodCode: food?.Code ?? string.Empty,
            FoodName: food?.Name ?? "Thực phẩm đã lưu",
            ServingUnit: food?.ServingUnit ?? "khẩu phần",
            IsSnackAllowed: food?.IsSnackAllowed ?? false,
            Servings: log.Servings,
            Kcal: log.Kcal,
            ProteinG: log.ProteinG,
            CarbG: log.CarbG,
            FatG: log.FatG,
            LoggedAt: log.LoggedAt,
            FoodImageUrl: food is null
                ? null
                : (string.IsNullOrWhiteSpace(food.ImageUrl)
                    ? CoreCatalogSeeder.TryGetDefaultFoodImageUrl(food.Code)
                    : food.ImageUrl));
}

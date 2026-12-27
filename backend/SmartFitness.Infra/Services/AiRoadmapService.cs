using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;

namespace SmartFitness.Infra.Services;

public sealed partial class AiRoadmapService(
    SmartFitnessDbContext dbContext,
    IAiKeyPoolService keyPoolService,
    IAiRoadmapClient roadmapClient,
    AiKeyPoolOptions keyPoolOptions,
    IEventLogService eventLogService) : IAiRoadmapService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    [GeneratedRegex(@"\b\d+(?:[.,]\d+)?\s*(?:kcal|calo|calories|g\s*(?:đạm|protein|carb|tinh bột|béo|fat))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MinorMacroMentionRegex();

    public async Task<AiRoadmapDto> GenerateRoadmapAsync(
        Guid memberId,
        int daysPerWeek,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        var clampedDays = daysPerWeek is >= 3 and <= 5
            ? daysPerWeek
            : throw new DomainException(
                "INVALID_DAYS_PER_WEEK",
                "Số buổi tập mỗi tuần phải từ 3 đến 5 ngày.",
                400);

        var today = VietnamTime.Today;
        var usage = await dbContext.AiRoadmapUsages
            .FirstOrDefaultAsync(x => x.MemberId == memberId && x.UsageDate == today, ct);

        if ((usage?.Count ?? 0) >= AiComplianceConstants.DailyRoadmapLimit)
        {
            throw new DomainException(
                "ROADMAP_DAILY_LIMIT",
                $"Bạn đã sử dụng hết {AiComplianceConstants.DailyRoadmapLimit} lượt tạo lộ trình AI hôm nay. Vui lòng quay lại vào ngày mai.",
                429);
        }

        // Tiền lọc cứng BR-01 (chấn thương đang hoạt động) & BR-02 (chỉ thiết bị Available) — X-05
        var activeInjuryCodes = (await dbContext.MemberInjuries
            .AsNoTracking()
            .Where(i => i.MemberId == memberId && i.IsActive)
            .Select(i => i.InjuryCode)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var exercises = await dbContext.Exercises
            .AsNoTracking()
            .Include(e => e.Contraindications)
            .Include(e => e.Equipment)
            .Where(e => e.IsActive)
            .ToListAsync(ct);

        var safeExercises = exercises
            .Where(e => !e.Contraindications.Any(c => activeInjuryCodes.Contains(c.InjuryCode)))
            .Where(e => e.Equipment is null || e.Equipment.Status == GymEquipmentStatus.Available)
            .Select(e => new SafeExerciseCandidate(
                Id: e.Id,
                Code: e.Code,
                Name: e.Name,
                PrimaryMuscle: e.PrimaryMuscle,
                Difficulty: e.Difficulty,
                EquipmentName: e.Equipment?.Name))
            .ToList();

        var safeFoods = await dbContext.FoodItems
            .AsNoTracking()
            .Where(f => f.IsActive)
            .Select(f => new SafeFoodCandidate(
                Id: f.Id,
                Code: f.Code,
                Name: f.Name,
                ServingUnit: f.ServingUnit,
                Calories: f.Calories,
                ProteinG: f.ProteinG,
                CarbG: f.CarbG,
                FatG: f.FatG,
                IsSnackAllowed: f.IsSnackAllowed))
            .ToListAsync(ct);

        var allowedExerciseMap = safeExercises.ToDictionary(x => x.Id);
        var allowedFoodMap = safeFoods.ToDictionary(x => x.Id);

        // Tính chỉ số cơ thể & mục tiêu tất định (bảo vệ BR-06 / X-07 cho người dưới 18 tuổi)
        var profile = await dbContext.MemberProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == memberId, ct);

        int? ageYears = null;
        var isUnder18 = false;
        decimal? bmi = null;
        decimal? tdeeKcal = null;
        decimal? targetKcal = null;
        decimal? proteinG = null;
        decimal? carbG = null;
        decimal? fatG = null;

        var goal = profile?.Goal ?? FitnessGoal.Maintain;
        var activityLevel = profile?.ActivityLevel ?? ActivityLevel.Sedentary;

        if (profile?.DateOfBirth.HasValue == true)
        {
            ageYears = BodyMetricsCalculator.CalculateAgeYears(profile.DateOfBirth.Value, today);
            isUnder18 = ageYears < 18;
        }

        if (profile?.HeightCm is > 0m && profile.WeightKg is > 0m)
        {
            var calc = NutritionTargetCalculator.Calculate(
                dob: profile.DateOfBirth,
                gender: profile.Gender,
                heightCm: profile.HeightCm.Value,
                weightKg: profile.WeightKg.Value,
                activityLevel: activityLevel,
                goal: goal,
                isTrainingDay: true,
                today: today);

            bmi = calc.Bmi;
            isUnder18 = isUnder18 || calc.IsUnder18;
            if (!isUnder18)
            {
                tdeeKcal = calc.TdeeKcal;
                targetKcal = calc.TargetKcal;
                proteinG = calc.ProteinG;
                carbG = calc.CarbG;
                fatG = calc.FatG;
            }
        }

        var geminiModel = string.IsNullOrWhiteSpace(keyPoolOptions.GeminiModel)
            ? AiComplianceConstants.DefaultGeminiModel
            : keyPoolOptions.GeminiModel.Trim();

        // Payload gửi sang ai-service: TUYỆT ĐỐI 0% PII!
        var baseProxyExercises = safeExercises
            .Select(ex => new AiSafeExerciseProxyItem(
                Id: ex.Id.ToString(),
                Code: ex.Code,
                Name: ex.Name,
                PrimaryMuscle: ex.PrimaryMuscle.ToString(),
                Difficulty: ex.Difficulty.ToString()))
            .ToList();

        var baseProxyFoods = safeFoods
            .Select(f => new AiSafeFoodProxyItem(
                Id: f.Id.ToString(),
                Code: f.Code,
                Name: f.Name,
                ServingUnit: f.ServingUnit,
                Calories: isUnder18 ? 0m : f.Calories,
                ProteinG: isUnder18 ? 0m : f.ProteinG,
                CarbG: isUnder18 ? 0m : f.CarbG,
                FatG: isUnder18 ? 0m : f.FatG,
                IsSnackAllowed: f.IsSnackAllowed))
            .ToList();

        var generatedSource = AiRoadmapSource.TemplateFallback;
        AiRoadmapPayloadDto? finalPayload = null;
        var droppedUnsafeExerciseCount = 0;

        if (safeExercises.Count > 0)
        {
            var triedKeyIds = new HashSet<Guid>();
            for (var attempt = 0; attempt < AiComplianceConstants.MaxAiAttempts; attempt++)
            {
                var acquiredKey = await keyPoolService.AcquireNextKeyAsync(
                    AiComplianceConstants.DefaultGeminiProvider,
                    VietnamTime.NowUtc,
                    ct);

                if (acquiredKey is null || !triedKeyIds.Add(acquiredKey.Id))
                {
                    break;
                }

                var proxyRequest = new AiRoadmapProxyRequest(
                    AgeYears: ageYears,
                    Gender: profile?.Gender?.ToString(),
                    Bmi: bmi,
                    TdeeKcal: isUnder18 ? null : tdeeKcal,
                    IsUnder18: isUnder18,
                    Goal: goal.ToString(),
                    ActivityLevel: activityLevel.ToString(),
                    DaysPerWeek: clampedDays,
                    SafeExercises: baseProxyExercises,
                    SafeFoods: baseProxyFoods,
                    GeminiApiKey: acquiredKey.DecryptedApiKey,
                    GeminiModel: geminiModel);

                var clientResult = await roadmapClient.GenerateRoadmapAsync(proxyRequest, ct);

                if (clientResult.Success && clientResult.Payload is not null)
                {
                    await keyPoolService.ReportSuccessAsync(acquiredKey.Id, ct);

                    var postFiltered = PostFilterPayload(
                        clientResult.Payload,
                        allowedExerciseMap,
                        allowedFoodMap,
                        isUnder18,
                        targetKcal,
                        proteinG,
                        carbG,
                        fatG,
                        out var droppedCount);

                    droppedUnsafeExerciseCount += droppedCount;

                    if (postFiltered.WorkoutDays.Count > 0)
                    {
                        finalPayload = postFiltered;
                        generatedSource = AiRoadmapSource.Gemini;
                    }

                    break;
                }

                var isRateLimitOrUnavailable = clientResult.StatusCode is 429 or 503;
                await keyPoolService.ReportFailureAsync(
                    acquiredKey.Id,
                    isRateLimitOrUnavailable,
                    ct);

                if (!isRateLimitOrUnavailable)
                {
                    break;
                }
            }
        }

        if (droppedUnsafeExerciseCount > 0)
        {
            await eventLogService.LogAsync(
                actorId: memberId,
                actorRole: UserRole.Member.ToString(),
                action: "ai_roadmap.unsafe_exercises_dropped",
                entity: "ai_roadmaps",
                entityId: null,
                metadata: new
                {
                    droppedUnsafeExerciseCount,
                    activeInjuryCount = activeInjuryCodes.Count,
                    fellBackToTemplate = finalPayload is null
                },
                ipAddress: ipAddress,
                ct: ct);
        }

        if (finalPayload is null)
        {
            generatedSource = AiRoadmapSource.TemplateFallback;
            finalPayload = TemplateRoadmapGenerator.Generate(
                daysPerWeek: clampedDays,
                goal: goal,
                isUnder18: isUnder18,
                targetKcal: targetKcal,
                proteinG: proteinG,
                carbG: carbG,
                fatG: fatG,
                safeExercises: safeExercises,
                safeFoods: safeFoods);
        }

        // Chốt chặn cuối bảo vệ BR-06 / X-07: hội viên dưới 18 tuổi tuyệt đối không trả Calo/Macro
        if (isUnder18)
        {
            finalPayload = finalPayload with
            {
                TargetKcal = null,
                ProteinG = null,
                CarbG = null,
                FatG = null
            };
        }

        var nowUtc = VietnamTime.NowUtc;
        var roadmapEntity = new AiRoadmap
        {
            Id = Guid.NewGuid(),
            MemberId = memberId,
            GeneratedSource = generatedSource,
            IsUnder18 = isUnder18,
            DaysPerWeek = clampedDays,
            PayloadJson = JsonSerializer.Serialize(finalPayload, JsonOptions),
            DisclaimerVi = AiComplianceConstants.MedicalDisclaimerVi,
            AiDisclosureVi = AiComplianceConstants.AiDisclosureVi,
            EscalationHintVi = AiComplianceConstants.EscalationHintVi,
            DroppedUnsafeExerciseCount = droppedUnsafeExerciseCount,
            CreatedAt = nowUtc
        };

        dbContext.AiRoadmaps.Add(roadmapEntity);

        if (usage is null)
        {
            usage = new AiRoadmapUsage
            {
                MemberId = memberId,
                UsageDate = today,
                Count = 1
            };
            dbContext.AiRoadmapUsages.Add(usage);
        }
        else
        {
            usage.Count += 1;
        }

        // BR-05: tuyệt đối KHÔNG chỉnh sửa bảng WorkoutPlans / WorkoutPlanItems.
        await dbContext.SaveChangesAsync(ct);

        await eventLogService.LogAsync(
            actorId: memberId,
            actorRole: UserRole.Member.ToString(),
            action: "ai_roadmap.generated",
            entity: "ai_roadmaps",
            entityId: roadmapEntity.Id.ToString(),
            metadata: new
            {
                source = roadmapEntity.GeneratedSource.ToString(),
                roadmapEntity.DaysPerWeek,
                roadmapEntity.IsUnder18,
                roadmapEntity.DroppedUnsafeExerciseCount,
                usageCountToday = usage.Count
            },
            ipAddress: ipAddress,
            ct: ct);

        return MapDto(roadmapEntity, finalPayload);
    }

    public async Task<AiRoadmapDto?> GetLatestRoadmapAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var entity = await dbContext.AiRoadmaps
            .AsNoTracking()
            .Where(x => x.MemberId == memberId)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (entity is null)
        {
            return null;
        }

        var payload = DeserializePayload(entity.PayloadJson, entity.IsUnder18);
        return MapDto(entity, payload);
    }

    public async Task<AiRoadmapDto?> GetMemberLatestRoadmapAsync(
        Guid memberId,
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
                "Bạn không có quyền xem lộ trình AI của hội viên khác.",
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

        return await GetLatestRoadmapAsync(memberId, ct);
    }

    public async Task<AiRoadmapQuotaDto> GetTodayQuotaAsync(
        Guid memberId,
        CancellationToken ct = default)
    {
        var today = VietnamTime.Today;
        var used = await dbContext.AiRoadmapUsages
            .AsNoTracking()
            .Where(x => x.MemberId == memberId && x.UsageDate == today)
            .Select(x => (int?)x.Count)
            .FirstOrDefaultAsync(ct) ?? 0;

        return new AiRoadmapQuotaDto(
            UsageDate: today,
            DailyLimit: AiComplianceConstants.DailyRoadmapLimit,
            UsedToday: used,
            RemainingToday: Math.Max(0, AiComplianceConstants.DailyRoadmapLimit - used));
    }

    private static AiRoadmapPayloadDto PostFilterPayload(
        AiRoadmapRawPayload rawPayload,
        Dictionary<Guid, SafeExerciseCandidate> allowedExerciseMap,
        Dictionary<Guid, SafeFoodCandidate> allowedFoodMap,
        bool isUnder18,
        decimal? targetKcal,
        decimal? proteinG,
        decimal? carbG,
        decimal? fatG,
        out int droppedUnsafeExerciseCount)
    {
        droppedUnsafeExerciseCount = 0;
        var filteredDays = new List<AiRoadmapWorkoutDayDto>();

        var nextDayIndex = 1;
        foreach (var rawDay in rawPayload.WorkoutDays)
        {
            var filteredExercises = new List<AiRoadmapExerciseDto>();
            var seenInDay = new HashSet<Guid>();

            foreach (var rawEx in rawDay.Exercises)
            {
                if (!Guid.TryParse(rawEx.ExerciseId, out var exId)
                    || !allowedExerciseMap.TryGetValue(exId, out var safeEx))
                {
                    droppedUnsafeExerciseCount += 1;
                    continue;
                }

                if (!seenInDay.Add(exId))
                {
                    continue;
                }

                var sets = Math.Clamp(rawEx.Sets <= 0 ? 3 : rawEx.Sets, 1, 10);
                var reps = string.IsNullOrWhiteSpace(rawEx.Reps)
                    ? "10-12"
                    : rawEx.Reps.Trim()[..Math.Min(rawEx.Reps.Trim().Length, 32)];
                var restSeconds = Math.Clamp(rawEx.RestSeconds <= 0 ? 60 : rawEx.RestSeconds, 15, 300);

                filteredExercises.Add(new AiRoadmapExerciseDto(
                    ExerciseId: safeEx.Id,
                    ExerciseName: safeEx.Name,
                    PrimaryMuscle: safeEx.PrimaryMuscle.ToString(),
                    PrimaryMuscleLabel: safeEx.PrimaryMuscle.ToVietnameseLabel(),
                    Sets: sets,
                    Reps: reps,
                    RestSeconds: restSeconds,
                    Note: string.IsNullOrWhiteSpace(rawEx.Note)
                        ? null
                        : SanitizeMinorText(rawEx.Note, isUnder18)));
            }

            if (filteredExercises.Count > 0)
            {
                filteredDays.Add(new AiRoadmapWorkoutDayDto(
                    DayIndex: nextDayIndex++,
                    Focus: string.IsNullOrWhiteSpace(rawDay.Focus) ? "Toàn thân" : rawDay.Focus.Trim(),
                    Exercises: filteredExercises));
            }
        }

        var filteredMeals = new List<AiRoadmapMealSuggestionDto>();
        foreach (var rawMeal in rawPayload.MealSuggestions)
        {
            if (!NutritionLabels.TryParseMealType(rawMeal.MealType, out var mealType))
            {
                continue;
            }

            if (!Guid.TryParse(rawMeal.FoodId, out var foodId)
                || !allowedFoodMap.TryGetValue(foodId, out var safeFood))
            {
                continue;
            }

            if (mealType == MealType.Snack && !safeFood.IsSnackAllowed)
            {
                continue;
            }

            var servings = Math.Clamp(rawMeal.Servings <= 0m ? 1m : rawMeal.Servings, 0.25m, 10m);
            filteredMeals.Add(new AiRoadmapMealSuggestionDto(
                MealType: mealType.ToString(),
                MealTypeLabel: mealType.ToVietnameseLabel(),
                FoodId: safeFood.Id,
                FoodName: safeFood.Name,
                ServingUnit: safeFood.ServingUnit,
                Servings: Math.Round(servings, 2, MidpointRounding.AwayFromZero),
                Note: string.IsNullOrWhiteSpace(rawMeal.Note)
                    ? null
                    : SanitizeMinorText(rawMeal.Note, isUnder18)));
        }

        var summary = string.IsNullOrWhiteSpace(rawPayload.Summary)
            ? (isUnder18
                ? "Lộ trình gợi ý AI mang tính tham khảo cho hội viên dưới 18 tuổi (BR-06), không tự động hiển thị định mức Calo/Macro."
                : "Lộ trình gợi ý AI mang tính tham khảo, được lọc an toàn theo hồ sơ chấn thương và thiết bị sẵn sàng.")
            : SanitizeMinorText(rawPayload.Summary, isUnder18);

        return new AiRoadmapPayloadDto(
            Summary: summary,
            TargetKcal: isUnder18 ? null : targetKcal,
            ProteinG: isUnder18 ? null : proteinG,
            CarbG: isUnder18 ? null : carbG,
            FatG: isUnder18 ? null : fatG,
            WorkoutDays: filteredDays,
            MealSuggestions: filteredMeals);
    }

    private static string SanitizeMinorText(string rawText, bool isUnder18)
    {
        var trimmed = rawText.Trim();
        if (!isUnder18)
        {
            return trimmed;
        }

        return MinorMacroMentionRegex().IsMatch(trimmed)
            ? "Nội dung tham khảo dành cho hội viên dưới 18 tuổi (BR-06): đã ẩn các con số năng lượng và dưỡng chất tự động. Vui lòng tham khảo phụ huynh hoặc chuyên gia dinh dưỡng nhi khoa."
            : trimmed;
    }

    private static AiRoadmapPayloadDto DeserializePayload(string? json, bool isUnder18)
    {
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<AiRoadmapPayloadDto>(json, JsonOptions);
                if (parsed is not null)
                {
                    return isUnder18
                        ? parsed with
                        {
                            TargetKcal = null,
                            ProteinG = null,
                            CarbG = null,
                            FatG = null
                        }
                        : parsed;
                }
            }
            catch (JsonException)
            {
                // Fallback an toàn nếu payload lưu trữ bị lỗi cấu trúc.
            }
        }

        return new AiRoadmapPayloadDto(
            Summary: "Không thể đọc chi tiết lộ trình AI đã lưu.",
            TargetKcal: null,
            ProteinG: null,
            CarbG: null,
            FatG: null,
            WorkoutDays: [],
            MealSuggestions: []);
    }

    private static AiRoadmapDto MapDto(AiRoadmap entity, AiRoadmapPayloadDto payload) =>
        new(
            Id: entity.Id,
            MemberId: entity.MemberId,
            GeneratedSource: entity.GeneratedSource.ToString(),
            GeneratedSourceLabel: entity.GeneratedSource.ToVietnameseLabel(entity.IsUnder18),
            IsUnder18: entity.IsUnder18,
            DaysPerWeek: entity.DaysPerWeek,
            Payload: payload,
            DisclaimerVi: entity.DisclaimerVi,
            AiDisclosureVi: entity.AiDisclosureVi,
            EscalationHintVi: entity.EscalationHintVi,
            DroppedUnsafeExerciseCount: entity.DroppedUnsafeExerciseCount,
            CreatedAt: entity.CreatedAt);
}

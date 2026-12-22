using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class AiRoadmapAndKeyPoolTests
{
    private const string TestEncryptionKey = "unit-test-ai-keypool-master-secret-32b!";

    private sealed class FakeAiRoadmapClient(Func<AiRoadmapProxyRequest, AiRoadmapClientResult> handler)
        : IAiRoadmapClient
    {
        public List<AiRoadmapProxyRequest> CapturedRequests { get; } = [];

        public Task<AiRoadmapClientResult> GenerateRoadmapAsync(
            AiRoadmapProxyRequest request,
            CancellationToken ct = default)
        {
            CapturedRequests.Add(request);
            return Task.FromResult(handler(request));
        }
    }

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"ai_roadmap_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static AiKeyPoolOptions CreateKeyPoolOptions(int cooldownSeconds = 60) =>
        new()
        {
            EncryptionKey = TestEncryptionKey,
            CooldownSeconds = cooldownSeconds,
            GeminiModel = "gemini-2.5-flash",
            RoadmapTimeoutSeconds = 20
        };

    private static (AiKeyPoolService KeyPool, AiRoadmapService RoadmapService) CreateServices(
        SmartFitnessDbContext db,
        IAiRoadmapClient client,
        int cooldownSeconds = 60)
    {
        var eventLogs = new EventLogService(db);
        var options = CreateKeyPoolOptions(cooldownSeconds);
        var keyPool = new AiKeyPoolService(db, options, eventLogs, NullLogger<AiKeyPoolService>.Instance);
        var roadmap = new AiRoadmapService(db, keyPool, client, options, eventLogs);
        return (keyPool, roadmap);
    }

    private static async Task<(User Member, Exercise SafeUpper, Exercise KneeUnsafe, Exercise MaintenanceMachine, FoodItem MainFood, FoodItem SnackFood)> SeedScenarioAsync(
        SmartFitnessDbContext db,
        DateOnly? dob = null,
        Gender gender = Gender.Male,
        bool addKneeInjury = true)
    {
        var nowUtc = VietnamTime.NowUtc;
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = "nguyen.van.an@pii-secret.local",
            Phone = "0909123456",
            FullName = "Nguyễn Văn An PII",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Users.Add(member);

        db.MemberProfiles.Add(new MemberProfile
        {
            UserId = member.Id,
            DateOfBirth = dob ?? VietnamTime.Today.AddYears(-26),
            Gender = gender,
            HeightCm = 175m,
            WeightKg = 72m,
            ActivityLevel = ActivityLevel.Moderate,
            Goal = FitnessGoal.GainMuscle,
            HasActiveInjuryAlert = addKneeInjury,
            UpdatedAt = nowUtc
        });

        if (addKneeInjury)
        {
            db.MemberInjuries.Add(new MemberInjury
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                InjuryCode = InjuryCatalog.KneeInjury,
                Severity = InjurySeverity.Severe,
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            });
        }

        var availableBench = new GymEquipment
        {
            Id = Guid.NewGuid(),
            Code = "EQ_BENCH_01",
            Name = "Ghế đẩy ngực",
            Zone = "Free Weight",
            Status = GymEquipmentStatus.Available,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var maintenanceLegMachine = new GymEquipment
        {
            Id = Guid.NewGuid(),
            Code = "EQ_LEG_01",
            Name = "Máy đạp đùi",
            Zone = "Machine",
            Status = GymEquipmentStatus.Maintenance,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.GymEquipments.AddRange(availableBench, maintenanceLegMachine);

        var safeUpper = new Exercise
        {
            Id = Guid.NewGuid(),
            Code = "BENCH_PRESS",
            Name = "Đẩy ngực ngang",
            EquipmentId = availableBench.Id,
            PrimaryMuscle = MuscleGroup.Chest,
            Difficulty = ExerciseDifficulty.Beginner,
            SetupGuide = "Hạ tạ kiểm soát.",
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var kneeUnsafe = new Exercise
        {
            Id = Guid.NewGuid(),
            Code = "DEEP_SQUAT",
            Name = "Squat sâu",
            PrimaryMuscle = MuscleGroup.Legs,
            Difficulty = ExerciseDifficulty.Intermediate,
            SetupGuide = "Không dùng cho chấn thương gối.",
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var maintenanceMachine = new Exercise
        {
            Id = Guid.NewGuid(),
            Code = "LEG_PRESS_MACHINE",
            Name = "Đạp đùi trên máy",
            EquipmentId = maintenanceLegMachine.Id,
            PrimaryMuscle = MuscleGroup.Legs,
            Difficulty = ExerciseDifficulty.Beginner,
            SetupGuide = "Đang bảo trì.",
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        db.Exercises.AddRange(safeUpper, kneeUnsafe, maintenanceMachine);

        db.ExerciseContraindications.Add(new ExerciseContraindication
        {
            ExerciseId = kneeUnsafe.Id,
            InjuryCode = InjuryCatalog.KneeInjury
        });

        var mainFood = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "CHICKEN_RICE",
            Name = "Cơm ức gà",
            ServingUnit = "suất",
            Calories = 520m,
            ProteinG = 42m,
            CarbG = 55m,
            FatG = 12m,
            IsSnackAllowed = false,
            IsActive = true,
            CreatedAt = nowUtc
        };
        var snackFood = new FoodItem
        {
            Id = Guid.NewGuid(),
            Code = "GREEK_YOGURT",
            Name = "Sữa chua Hy Lạp",
            ServingUnit = "hộp",
            Calories = 130m,
            ProteinG = 15m,
            CarbG = 8m,
            FatG = 4m,
            IsSnackAllowed = true,
            IsActive = true,
            CreatedAt = nowUtc
        };
        db.FoodItems.AddRange(mainFood, snackFood);

        await db.SaveChangesAsync();
        return (member, safeUpper, kneeUnsafe, maintenanceMachine, mainFood, snackFood);
    }

    [Fact]
    public void AesGcmSecretProtector_RoundTripsAndRejectsWrongKey()
    {
        var keyBytes = AesGcmSecretProtector.DeriveKey(TestEncryptionKey);
        var otherKeyBytes = AesGcmSecretProtector.DeriveKey("different-wrong-key-material-32b!");
        const string rawSecret = "AIzaSySecretDemoKey987654";

        var (ciphertext, iv) = AesGcmSecretProtector.Encrypt(rawSecret, keyBytes);

        Assert.NotEqual(rawSecret, ciphertext);
        Assert.DoesNotContain(rawSecret, ciphertext);
        Assert.Equal(rawSecret, AesGcmSecretProtector.Decrypt(ciphertext, iv, keyBytes));
        Assert.Equal("...7654", AesGcmSecretProtector.BuildKeyHint(rawSecret));
        Assert.ThrowsAny<CryptographicException>(() =>
            AesGcmSecretProtector.Decrypt(ciphertext, iv, otherKeyBytes));
    }

    [Fact]
    public async Task X05_PreFilter_ExcludesKneeInjuryAndMaintenanceEquipmentFromAiAndFallback()
    {
        await using var db = CreateDbContext();
        var (member, safeUpper, kneeUnsafe, maintenanceMachine, _, _) = await SeedScenarioAsync(db);
        var fakeClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(false, 503, null, "down"));
        var (keyPool, roadmapService) = CreateServices(db, fakeClient);

        await keyPool.AddKeyAsync("gemini", "Key chính", "AIzaFakeKeyPrimary1111", Guid.NewGuid());

        var result = await roadmapService.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);

        Assert.Equal(AiRoadmapSource.TemplateFallback.ToString(), result.GeneratedSource);
        Assert.NotEmpty(fakeClient.CapturedRequests);

        var sentExerciseIds = fakeClient.CapturedRequests[0].SafeExercises
            .Select(x => x.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains(safeUpper.Id.ToString(), sentExerciseIds);
        Assert.DoesNotContain(kneeUnsafe.Id.ToString(), sentExerciseIds);
        Assert.DoesNotContain(maintenanceMachine.Id.ToString(), sentExerciseIds);

        var fallbackIds = result.Payload.WorkoutDays
            .SelectMany(d => d.Exercises)
            .Select(e => e.ExerciseId)
            .ToHashSet();
        Assert.Contains(safeUpper.Id, fallbackIds);
        Assert.DoesNotContain(kneeUnsafe.Id, fallbackIds);
        Assert.DoesNotContain(maintenanceMachine.Id, fallbackIds);
    }

    [Fact]
    public async Task PostFilter_DropsHallucinatedOrUnsafeExercises_AndFallsBackWhenAllDropped()
    {
        await using var db = CreateDbContext();
        var (member, safeUpper, kneeUnsafe, _, mainFood, _) = await SeedScenarioAsync(db);

        // Trường hợp 1: 1 bài hợp lệ + 1 bài chấn thương/giả mạo -> loại bỏ bài nguy hiểm và ghi log
        var partialUnsafeClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(
                true,
                200,
                new AiRoadmapRawPayload(
                    Summary: "Gợi ý thử",
                    WorkoutDays:
                    [
                        new AiRoadmapRawWorkoutDay(
                            1,
                            "Ngực",
                            [
                                new AiRoadmapRawExerciseItem(safeUpper.Id.ToString(), 3, "10-12", 60, null),
                                new AiRoadmapRawExerciseItem(kneeUnsafe.Id.ToString(), 4, "8", 90, null),
                                new AiRoadmapRawExerciseItem("hallucinated-not-a-guid", 3, "10", 60, null)
                            ])
                    ],
                    MealSuggestions:
                    [
                        new AiRoadmapRawMealSuggestion("Lunch", mainFood.Id.ToString(), 1m, null),
                        new AiRoadmapRawMealSuggestion("Snack", mainFood.Id.ToString(), 1m, "Không phải món phụ")
                    ]),
                null));

        var (keyPool1, roadmap1) = CreateServices(db, partialUnsafeClient);
        await keyPool1.AddKeyAsync("gemini", "Key A", "AIzaFakeKeyAlpha1234", Guid.NewGuid());

        var res1 = await roadmap1.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);
        Assert.Equal(AiRoadmapSource.Gemini.ToString(), res1.GeneratedSource);
        Assert.Equal(2, res1.DroppedUnsafeExerciseCount);
        Assert.Single(res1.Payload.WorkoutDays.SelectMany(d => d.Exercises));
        Assert.Equal(safeUpper.Id, res1.Payload.WorkoutDays[0].Exercises[0].ExerciseId);
        // Món không được đánh dấu IsSnackAllowed bị loại khỏi bữa phụ
        Assert.Single(res1.Payload.MealSuggestions);

        var droppedLog = await db.EventLogs
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Action == "ai_roadmap.unsafe_exercises_dropped");
        Assert.NotNull(droppedLog);

        // Trường hợp 2: 100% bài tập bị loại -> tự động chuyển sang TemplateFallback
        var allUnsafeClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(
                true,
                200,
                new AiRoadmapRawPayload(
                    Summary: "Tất cả bài đều nguy hiểm",
                    WorkoutDays:
                    [
                        new AiRoadmapRawWorkoutDay(
                            1,
                            "Chân",
                            [new AiRoadmapRawExerciseItem(kneeUnsafe.Id.ToString(), 4, "10", 90, null)])
                    ],
                    MealSuggestions: []),
                null));

        var (_, roadmap2) = CreateServices(db, allUnsafeClient);
        var res2 = await roadmap2.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);
        Assert.Equal(AiRoadmapSource.TemplateFallback.ToString(), res2.GeneratedSource);
        Assert.Equal(1, res2.DroppedUnsafeExerciseCount);
        Assert.All(
            res2.Payload.WorkoutDays.SelectMany(d => d.Exercises),
            e => Assert.Equal(safeUpper.Id, e.ExerciseId));
    }

    [Fact]
    public async Task KeyPool_EncryptsAtRest_FailoversOn429_RoundRobins_AndNeverLogsRawKeys()
    {
        await using var db = CreateDbContext();
        var (member, safeUpper, _, _, _, _) = await SeedScenarioAsync(db);
        const string rawKey1 = "AIzaRawSecretFirstKey1111";
        const string rawKey2 = "AIzaRawSecretSecondKey2222";

        var callCount = 0;
        var failoverClient = new FakeAiRoadmapClient(req =>
        {
            callCount++;
            if (req.GeminiApiKey == rawKey1)
            {
                return new AiRoadmapClientResult(false, 429, null, "rate limited");
            }

            return new AiRoadmapClientResult(
                true,
                200,
                new AiRoadmapRawPayload(
                    Summary: "Thành công nhờ khóa dự phòng",
                    WorkoutDays:
                    [
                        new AiRoadmapRawWorkoutDay(
                            1,
                            "Ngực",
                            [new AiRoadmapRawExerciseItem(safeUpper.Id.ToString(), 3, "10-12", 60, null)])
                    ],
                    MealSuggestions: []),
                null);
        });

        var (keyPool, roadmapService) = CreateServices(db, failoverClient);
        var added1 = await keyPool.AddKeyAsync("gemini", "Key 1", rawKey1, Guid.NewGuid());
        var added2 = await keyPool.AddKeyAsync("gemini", "Key 2", rawKey2, Guid.NewGuid());

        // Lưu trữ mã hóa: ciphertext != khóa gốc
        var stored1 = await db.AiApiKeys.AsNoTracking().FirstAsync(k => k.Id == added1.Id);
        Assert.NotEqual(rawKey1, stored1.KeyCiphertext);
        Assert.DoesNotContain(rawKey1, stored1.KeyCiphertext);
        Assert.Equal("...1111", added1.KeyHint);

        // API list không lộ ciphertext/raw key
        var listed = await keyPool.ListKeysAsync();
        var listedJson = JsonSerializer.Serialize(listed);
        Assert.DoesNotContain(rawKey1, listedJson);
        Assert.DoesNotContain(rawKey2, listedJson);
        Assert.DoesNotContain(stored1.KeyCiphertext, listedJson);

        // Failover: Key 1 trả 429 -> CoolingDown -> tự thử Key 2 -> thành công (Gemini)
        var result = await roadmapService.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);
        Assert.Equal(2, callCount);
        Assert.Equal(AiRoadmapSource.Gemini.ToString(), result.GeneratedSource);

        var refreshed1 = await db.AiApiKeys.AsNoTracking().FirstAsync(k => k.Id == added1.Id);
        var refreshed2 = await db.AiApiKeys.AsNoTracking().FirstAsync(k => k.Id == added2.Id);
        Assert.Equal(AiKeyStatus.CoolingDown, refreshed1.Status);
        Assert.NotNull(refreshed1.CooldownUntil);
        Assert.Equal(1, refreshed1.FailureCount);
        Assert.Equal(AiKeyStatus.Active, refreshed2.Status);
        Assert.Equal(0, refreshed2.FailureCount);

        // Event logs tuyệt đối không chứa khóa gốc
        var allLogs = await db.EventLogs.AsNoTracking().ToListAsync();
        foreach (var log in allLogs)
        {
            Assert.DoesNotContain(rawKey1, log.MetadataJson);
            Assert.DoesNotContain(rawKey2, log.MetadataJson);
        }

        // Round-robin + tự hồi phục khóa sau cooldown
        var futureUtc = refreshed1.CooldownUntil!.Value.AddSeconds(5);
        var nextAcquired = await keyPool.AcquireNextKeyAsync("gemini", futureUtc);
        Assert.NotNull(nextAcquired);
        Assert.Equal(added1.Id, nextAcquired.Id); // Key 1 có LastUsedAt cũ hơn Key 2

        // Cả 2 khóa đều lỗi -> TemplateFallback vẫn trả thành công
        var alwaysDownClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(false, 429, null, "quota exceeded"));
        var (_, fallbackRoadmap) = CreateServices(db, alwaysDownClient);
        var fallbackRes = await fallbackRoadmap.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);
        Assert.Equal(AiRoadmapSource.TemplateFallback.ToString(), fallbackRes.GeneratedSource);
    }

    [Fact]
    public async Task Quota_AllowsThreeCalls_FourthThrows429RoadmapDailyLimit()
    {
        await using var db = CreateDbContext();
        var (member, _, _, _, _, _) = await SeedScenarioAsync(db);
        var fakeClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(false, 503, null, "down"));
        var (_, roadmapService) = CreateServices(db, fakeClient);

        for (var i = 0; i < 3; i++)
        {
            await roadmapService.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);
        }

        var quota = await roadmapService.GetTodayQuotaAsync(member.Id);
        Assert.Equal(3, quota.UsedToday);
        Assert.Equal(0, quota.RemainingToday);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            roadmapService.GenerateRoadmapAsync(member.Id, daysPerWeek: 3));
        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("ROADMAP_DAILY_LIMIT", ex.Code);
    }

    [Fact]
    public async Task X07_Br06_Under18_SuppressesTdeeAndMacrosEvenIfAiReturnsNumbers()
    {
        await using var db = CreateDbContext();
        var teenDob = VietnamTime.Today.AddYears(-16);
        var (teen, safeUpper, _, _, mainFood, _) = await SeedScenarioAsync(db, dob: teenDob, gender: Gender.Female);

        var leakyAiClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(
                true,
                200,
                new AiRoadmapRawPayload(
                    Summary: "Hãy ăn 2200 kcal mỗi ngày và 150g protein.",
                    WorkoutDays:
                    [
                        new AiRoadmapRawWorkoutDay(
                            1,
                            "Toàn thân",
                            [new AiRoadmapRawExerciseItem(safeUpper.Id.ToString(), 3, "10-12", 60, null)])
                    ],
                    MealSuggestions:
                    [
                        new AiRoadmapRawMealSuggestion("Lunch", mainFood.Id.ToString(), 1m, "Mục tiêu 520 kcal.")
                    ]),
                null));

        var (keyPool, roadmapService) = CreateServices(db, leakyAiClient);
        await keyPool.AddKeyAsync("gemini", "Key Teen Test", "AIzaFakeKeyTeen12345", Guid.NewGuid());

        var result = await roadmapService.GenerateRoadmapAsync(teen.Id, daysPerWeek: 3);

        Assert.True(result.IsUnder18);
        Assert.Null(leakyAiClient.CapturedRequests[0].TdeeKcal);
        Assert.True(leakyAiClient.CapturedRequests[0].IsUnder18);
        Assert.Null(result.Payload.TargetKcal);
        Assert.Null(result.Payload.ProteinG);
        Assert.Null(result.Payload.CarbG);
        Assert.Null(result.Payload.FatG);
        Assert.DoesNotContain("2200 kcal", result.Payload.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("520 kcal", result.Payload.MealSuggestions[0].Note ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ZeroPii_ProxyRequestExcludesMemberIdentityFields()
    {
        await using var db = CreateDbContext();
        var (member, _, _, _, _, _) = await SeedScenarioAsync(db);
        var fakeClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(false, 503, null, "down"));
        var (keyPool, roadmapService) = CreateServices(db, fakeClient);
        await keyPool.AddKeyAsync("gemini", "Key PII Check", "AIzaFakeKeyPii9999", Guid.NewGuid());

        await roadmapService.GenerateRoadmapAsync(member.Id, daysPerWeek: 3);

        var sent = fakeClient.CapturedRequests[0];
        var serialized = JsonSerializer.Serialize(sent);

        Assert.DoesNotContain(member.FullName, serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(member.Email!, serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(member.Phone!, serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(member.Id.ToString(), serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fullName", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phone", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("memberId", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Br05_GeneratingAiRoadmap_NeverOverwritesOrDeactivatesPtWorkoutPlan()
    {
        await using var db = CreateDbContext();
        var (member, safeUpper, _, _, _, _) = await SeedScenarioAsync(db);
        var nowUtc = VietnamTime.NowUtc;
        var ptId = Guid.NewGuid();
        var planId = Guid.NewGuid();

        db.Users.Add(new User
        {
            Id = ptId,
            Email = "pt@test.local",
            FullName = "HLV Minh",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        });
        db.WorkoutPlans.Add(new WorkoutPlan
        {
            Id = planId,
            MemberId = member.Id,
            PtId = ptId,
            Title = "Giáo án PT chính thức",
            Source = WorkoutPlanSource.PtManual,
            Status = WorkoutPlanStatus.Published,
            ReviewedByPt = true,
            ReviewedAt = nowUtc,
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
            Items =
            [
                new WorkoutPlanItem
                {
                    Id = Guid.NewGuid(),
                    PlanId = planId,
                    DayIndex = 1,
                    OrderIndex = 1,
                    ExerciseId = safeUpper.Id,
                    DisplayName = safeUpper.Name,
                    Sets = 4,
                    Reps = "8",
                    RestSeconds = 120
                }
            ]
        });
        await db.SaveChangesAsync();

        var fakeClient = new FakeAiRoadmapClient(_ =>
            new AiRoadmapClientResult(false, 503, null, "down"));
        var (_, roadmapService) = CreateServices(db, fakeClient);

        await roadmapService.GenerateRoadmapAsync(member.Id, daysPerWeek: 4);

        var ptPlanAfter = await db.WorkoutPlans
            .AsNoTracking()
            .Include(p => p.Items)
            .FirstAsync(p => p.Id == planId);
        Assert.True(ptPlanAfter.IsActive);
        Assert.Equal(WorkoutPlanStatus.Published, ptPlanAfter.Status);
        Assert.Equal("Giáo án PT chính thức", ptPlanAfter.Title);
        Assert.Single(ptPlanAfter.Items);
        Assert.Equal(4, ptPlanAfter.Items.First().Sets);
    }
}

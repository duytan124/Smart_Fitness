using Microsoft.EntityFrameworkCore;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class WorkoutPlanServiceTests
{
    private sealed class FakeAiExtractClient(
        Func<string, byte[], IReadOnlyList<AiExtractCatalogItem>, CancellationToken, Task<IReadOnlyList<AiExtractedWorkoutItemDto>>> handler)
        : IAiExtractClient
    {
        public Task<IReadOnlyList<AiExtractedWorkoutItemDto>> ExtractAsync(
            string fileName,
            byte[] fileBytes,
            IReadOnlyList<AiExtractCatalogItem> catalog,
            CancellationToken ct = default) =>
            handler(fileName, fileBytes, catalog, ct);
    }

    private static SmartFitnessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SmartFitnessDbContext>()
            .UseInMemoryDatabase($"workout_plan_tests_{Guid.NewGuid():N}")
            .Options;
        return new SmartFitnessDbContext(options);
    }

    private static WorkoutPlanService CreateService(
        SmartFitnessDbContext db,
        IAiExtractClient client,
        AiServiceOptions? options = null)
    {
        var eventLogService = new EventLogService(db);
        return new WorkoutPlanService(
            db,
            client,
            eventLogService,
            options ?? new AiServiceOptions
            {
                BaseUrl = "http://localhost:8000",
                ExtractTimeoutSeconds = 20,
                DailyExtractLimitPerPt = 10
            });
    }

    private static async Task<(User Pt, User Member, Exercise Exercise)> SeedBaseAsync(
        SmartFitnessDbContext db,
        bool withInjury = false)
    {
        var nowUtc = VietnamTime.NowUtc;
        var pt = new User
        {
            Id = Guid.NewGuid(),
            Email = $"pt-{Guid.NewGuid():N}@test.local",
            FullName = "HLV Test",
            PasswordHash = "hash",
            Role = UserRole.PT,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var member = new User
        {
            Id = Guid.NewGuid(),
            Email = $"member-{Guid.NewGuid():N}@test.local",
            FullName = "Hội viên Test",
            PasswordHash = "hash",
            Role = UserRole.Member,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };
        var profile = new MemberProfile
        {
            UserId = member.Id,
            HasActiveInjuryAlert = withInjury,
            UpdatedAt = nowUtc
        };
        var exercise = new Exercise
        {
            Id = Guid.NewGuid(),
            Code = "BARBELL_SQUAT",
            Name = "Squat tạ đòn",
            PrimaryMuscle = MuscleGroup.Legs,
            Difficulty = ExerciseDifficulty.Intermediate,
            SetupGuide = "Giữ lưng thẳng, xuống sâu kiểm soát.",
            IsActive = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc
        };

        db.Users.AddRange(pt, member);
        db.MemberProfiles.Add(profile);
        db.Exercises.Add(exercise);

        if (withInjury)
        {
            db.MemberInjuries.Add(new MemberInjury
            {
                Id = Guid.NewGuid(),
                MemberId = member.Id,
                InjuryCode = InjuryCatalog.KneeInjury,
                Severity = InjurySeverity.Moderate,
                IsActive = true,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc
            });
        }

        await db.SaveChangesAsync();
        return (pt, member, exercise);
    }

    private static FakeAiExtractClient CreateSuccessClient(Guid? matchedExerciseId = null) =>
        new((_, _, _, _) => Task.FromResult<IReadOnlyList<AiExtractedWorkoutItemDto>>(
        [
            new AiExtractedWorkoutItemDto(
                DayIndex: 1,
                OrderIndex: 1,
                RawName: "Squat tạ đòn",
                Sets: 4,
                Reps: "8-10",
                RestSeconds: 90,
                Note: "Khởi động kỹ",
                MatchedExerciseId: matchedExerciseId,
                MatchedExerciseName: matchedExerciseId.HasValue ? "Squat tạ đòn" : null,
                Confidence: 0.98)
        ]));

    [Fact]
    public async Task CreateOrPublish_AiExtractWithoutReview_Throws400ReviewRequired()
    {
        await using var db = CreateDbContext();
        var (pt, member, exercise) = await SeedBaseAsync(db);
        var service = CreateService(db, CreateSuccessClient(exercise.Id));

        var items = new[]
        {
            new WorkoutPlanItemInput(1, 1, exercise.Id, "Squat tạ đòn", 4, "8-10", 90, null)
        };

        // Case 1: CreatePlanAsync(publish: true, reviewedByPt: false)
        var createEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.CreatePlanAsync(
                pt.Id,
                isAdmin: false,
                new CreateWorkoutPlanRequest(
                    MemberId: member.Id,
                    Title: "Giáo án AI nháp",
                    Description: "Từ file docx",
                    Source: nameof(WorkoutPlanSource.PtAiExtract),
                    Publish: true,
                    ReviewedByPt: false,
                    Items: items)));

        Assert.Equal(400, createEx.StatusCode);
        Assert.Equal("REVIEW_REQUIRED", createEx.Code);

        // Case 2: Save as Draft then PublishPlanAsync(reviewedByPt: false)
        var draft = await service.CreatePlanAsync(
            pt.Id,
            isAdmin: false,
            new CreateWorkoutPlanRequest(
                MemberId: member.Id,
                Title: "Giáo án AI nháp",
                Description: "Chờ rà soát",
                Source: nameof(WorkoutPlanSource.PtAiExtract),
                Publish: false,
                ReviewedByPt: false,
                Items: items));

        Assert.Equal(nameof(WorkoutPlanStatus.Draft), draft.Status);

        var publishEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.PublishPlanAsync(pt.Id, isAdmin: false, draft.Id, reviewedByPt: false));

        Assert.Equal(400, publishEx.StatusCode);
        Assert.Equal("REVIEW_REQUIRED", publishEx.Code);
    }

    [Fact]
    public async Task Publish_AiExtractWithReview_SucceedsAndWritesEventLogs()
    {
        await using var db = CreateDbContext();
        var (pt, member, exercise) = await SeedBaseAsync(db);
        var service = CreateService(db, CreateSuccessClient(exercise.Id));

        var plan = await service.CreatePlanAsync(
            pt.Id,
            isAdmin: false,
            new CreateWorkoutPlanRequest(
                MemberId: member.Id,
                Title: "Giáo án tuần 1 (AI)",
                Description: "Đã rà soát kỹ",
                Source: nameof(WorkoutPlanSource.PtAiExtract),
                Publish: true,
                ReviewedByPt: true,
                Items:
                [
                    new WorkoutPlanItemInput(1, 1, exercise.Id, "Squat tạ đòn", 4, "8-10", 90, "Giữ form")
                ]),
            ipAddress: "127.0.0.1");

        Assert.Equal(nameof(WorkoutPlanStatus.Published), plan.Status);
        Assert.True(plan.ReviewedByPt);
        Assert.NotNull(plan.ReviewedAt);
        Assert.True(plan.IsActive);

        var logs = await db.EventLogs.ToListAsync();
        Assert.Contains(logs, l => l.Action == "WORKOUT_PLAN_CREATED" && l.EntityId == plan.Id.ToString());
    }

    [Fact]
    public async Task Extract_DailyQuotaEnforced_EleventhCallThrows429()
    {
        await using var db = CreateDbContext();
        var (pt, _, exercise) = await SeedBaseAsync(db);
        var service = CreateService(db, CreateSuccessClient(exercise.Id));

        for (var i = 1; i <= 10; i++)
        {
            await using var stream = new MemoryStream(new byte[] { 0x50, 0x4B, 0x03, 0x04 });
            var response = await service.ExtractDraftFromFileAsync(
                pt.Id,
                $"plan-{i}.docx",
                stream.Length,
                stream);

            Assert.Equal(i, response.UsedQuotaToday);
            Assert.Equal(10 - i, response.RemainingQuotaToday);
            Assert.Equal(10, response.DailyLimit);
        }

        await using var eleventhStream = new MemoryStream(new byte[] { 0x50, 0x4B, 0x03, 0x04 });
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.ExtractDraftFromFileAsync(
                pt.Id,
                "plan-11.docx",
                eleventhStream.Length,
                eleventhStream));

        Assert.Equal(429, ex.StatusCode);
        Assert.Equal("EXTRACT_DAILY_LIMIT", ex.Code);
        Assert.Equal(0, await db.WorkoutPlans.CountAsync());
    }

    [Fact]
    public async Task Extract_InvalidExtensionOrOversized_Throws400And413()
    {
        await using var db = CreateDbContext();
        var (pt, _, exercise) = await SeedBaseAsync(db);
        var service = CreateService(db, CreateSuccessClient(exercise.Id));

        await using var txtStream = new MemoryStream("Squat 4x10"u8.ToArray());
        var extEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ExtractDraftFromFileAsync(pt.Id, "notes.txt", txtStream.Length, txtStream));
        Assert.Equal(400, extEx.StatusCode);

        await using var largeStream = new MemoryStream([1, 2, 3]);
        var sizeEx = await Assert.ThrowsAsync<DomainException>(() =>
            service.ExtractDraftFromFileAsync(
                pt.Id,
                "huge.pdf",
                WorkoutPlanService.MaxExtractFileBytes + 1L,
                largeStream));
        Assert.Equal(413, sizeEx.StatusCode);
    }

    [Fact]
    public async Task Extract_TimeoutFromClient_Throws504WithoutIncrementingQuota()
    {
        await using var db = CreateDbContext();
        var (pt, _, _) = await SeedBaseAsync(db);
        var timeoutClient = new FakeAiExtractClient((_, _, _, _) =>
            throw new DomainException(
                "AI_EXTRACT_TIMEOUT",
                "Quá thời gian bóc tách giáo án (20 giây). Vui lòng thử lại hoặc nhập tay.",
                504));
        var service = CreateService(db, timeoutClient);

        await using var stream = new MemoryStream(new byte[] { 0x50, 0x4B, 0x03, 0x04 });
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.ExtractDraftFromFileAsync(pt.Id, "slow.docx", stream.Length, stream));

        Assert.Equal(504, ex.StatusCode);
        Assert.Equal("AI_EXTRACT_TIMEOUT", ex.Code);
        Assert.Equal(0, await db.AiExtractUsages.CountAsync());
        Assert.Equal(0, await db.WorkoutPlans.CountAsync());
    }

    [Fact]
    public async Task GetMemberActivePlan_ReturnsPublishedPlanAndInjuryAlertFlag()
    {
        await using var db = CreateDbContext();
        var (pt, member, exercise) = await SeedBaseAsync(db, withInjury: true);
        var service = CreateService(db, CreateSuccessClient(exercise.Id));

        var firstPlan = await service.CreatePlanAsync(
            pt.Id,
            isAdmin: false,
            new CreateWorkoutPlanRequest(
                member.Id,
                "Giáo án cũ",
                null,
                nameof(WorkoutPlanSource.PtManual),
                Publish: true,
                ReviewedByPt: true,
                Items: [new WorkoutPlanItemInput(1, 1, exercise.Id, "Squat tạ đòn", 3, "10", 60, null)]));

        var secondPlan = await service.CreatePlanAsync(
            pt.Id,
            isAdmin: false,
            new CreateWorkoutPlanRequest(
                member.Id,
                "Giáo án mới",
                "Mục tiêu tăng sức mạnh",
                nameof(WorkoutPlanSource.PtManual),
                Publish: true,
                ReviewedByPt: true,
                Items: [new WorkoutPlanItemInput(1, 1, exercise.Id, "Squat tạ đòn", 4, "8", 90, null)]));

        var result = await service.GetMemberActivePlanAsync(member.Id);
        Assert.NotNull(result.ActivePlan);
        Assert.Equal(secondPlan.Id, result.ActivePlan.Id);
        Assert.True(result.HasActiveInjuryAlert);
        Assert.Contains(InjuryCatalog.GetLabelVi(InjuryCatalog.KneeInjury), result.ActiveInjuryLabels);

        var oldReloaded = await db.WorkoutPlans.FindAsync(firstPlan.Id);
        Assert.NotNull(oldReloaded);
        Assert.False(oldReloaded.IsActive);
    }
}
